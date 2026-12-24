//! The words of the menu, measured and drawn by DirectWrite of Windows in the font of Windows. Only DirectWrite: Direct2D would
//! bring a graphics device along. DirectWrite draws white letters on a black bitmap, and how white a pixel is says how much
//! of it the letters cover; the colours come later (raster.rs).

use std::ffi::c_void;
use tysha_core::menu_layout::{Weight, Words};
use tysha_core::raster::Mask;
use windows::Win32::Foundation::COLORREF;
use windows::Win32::Graphics::DirectWrite::{
    DWRITE_FACTORY_TYPE_SHARED, DWRITE_FONT_STRETCH_NORMAL, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_WEIGHT,
    DWRITE_FONT_WEIGHT_BLACK, DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_WEIGHT_MEDIUM, DWRITE_FONT_WEIGHT_NORMAL,
    DWRITE_FONT_WEIGHT_SEMI_BOLD, DWRITE_GLYPH_RUN, DWRITE_GLYPH_RUN_DESCRIPTION, DWRITE_LINE_SPACING_METHOD_UNIFORM,
    DWRITE_MATRIX, DWRITE_MEASURING_MODE, DWRITE_PIXEL_GEOMETRY_FLAT, DWRITE_RENDERING_MODE_NATURAL_SYMMETRIC,
    DWRITE_STRIKETHROUGH, DWRITE_TEXT_ANTIALIAS_MODE_GRAYSCALE, DWRITE_TEXT_METRICS, DWRITE_UNDERLINE,
    DWRITE_WORD_WRAPPING_NO_WRAP, DWriteCreateFactory, IDWriteBitmapRenderTarget, IDWriteBitmapRenderTarget1, IDWriteFactory,
    IDWriteGdiInterop, IDWriteInlineObject, IDWritePixelSnapping_Impl, IDWriteRenderingParams, IDWriteTextLayout,
    IDWriteTextRenderer, IDWriteTextRenderer_Impl,
};
use windows::Win32::Graphics::Gdi::{BLACKNESS, BitBlt, GdiFlush, PatBlt, SRCCOPY};
use windows::core::{BOOL, IUnknown, Interface, Ref, Result, implement_decl, w};

use super::bitmap::Bitmap;

/// Wider than any line of the menu.
const ONE_LINE: f32 = 10_000.0;
/// Where the letters stand in a line of a given height: as WPF puts them.
const BASELINE: f32 = 0.811;

pub struct TextEngine {
    factory: IDWriteFactory,
    interop: IDWriteGdiInterop,
    /// No contrast and no gamma: a pixel half covered is half white.
    plain: IDWriteRenderingParams,
    renderer: IDWriteTextRenderer,
}

impl TextEngine {
    pub fn new() -> Result<Self> {
        // SAFETY: plain calls of DirectWrite, which counts the references of its objects itself.
        unsafe {
            let factory: IDWriteFactory = DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED)?;
            let interop = factory.GetGdiInterop()?;
            let plain = factory.CreateCustomRenderingParams(
                1.0,
                0.0,
                0.0,
                DWRITE_PIXEL_GEOMETRY_FLAT,
                DWRITE_RENDERING_MODE_NATURAL_SYMMETRIC,
            )?;
            Ok(Self { factory, interop, plain, renderer: Renderer.into() })
        }
    }

    /// `scale` is pixels for one point.
    fn layout(&self, words: &Words, scale: f64) -> Result<IDWriteTextLayout> {
        let scaled = |points: f64| (points * scale) as f32;
        let letters: Vec<u16> = words.text.encode_utf16().collect();
        // SAFETY: DirectWrite copies the letters and the names.
        unsafe {
            let format = self.factory.CreateTextFormat(
                w!("Segoe UI"),
                None,
                weight(words.weight),
                DWRITE_FONT_STYLE_NORMAL,
                DWRITE_FONT_STRETCH_NORMAL,
                scaled(words.size),
                w!(""),
            )?;
            if words.width.is_none() {
                format.SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP)?;
            }
            if let Some(line) = words.line_height {
                format.SetLineSpacing(DWRITE_LINE_SPACING_METHOD_UNIFORM, scaled(line), scaled(line) * BASELINE)?;
            }
            self.factory.CreateTextLayout(&letters, &format, words.width.map_or(ONE_LINE, scaled), ONE_LINE)
        }
    }

    /// Width and height in points.
    pub fn measure(&self, words: &Words) -> Result<(f64, f64)> {
        let size = metrics(&self.layout(words, 1.0)?)?;
        Ok((f64::from(size.widthIncludingTrailingWhitespace), f64::from(size.height)))
    }

    /// The pixels that the words cover, from the left top corner `at` in pixels of the window.
    pub fn write(&self, words: &Words, at: (f64, f64), scale: f64) -> Result<Mask> {
        let layout = self.layout(words, scale)?;
        let size = metrics(&layout)?;
        // Letters may reach a little out of their line on every side.
        let around = (words.size * scale / 2.0).ceil() as i32 + 1;
        let (left, top) = (at.0.floor() as i32 - around, at.1.floor() as i32 - around);
        let width = size.widthIncludingTrailingWhitespace.ceil() as i32 + 1 + 2 * around;
        let height = size.height.ceil() as i32 + 1 + 2 * around;
        // SAFETY: the target and the bitmap outlive every call that gets their contexts, and the renderer uses the pointer to
        // the page only during Draw.
        unsafe {
            let target = self.interop.CreateBitmapRenderTarget(None, width as u32, height as u32)?;
            target.SetPixelsPerDip(1.0)?;
            // Only since Windows 8; without it the letters would have coloured edges, which `covered` evens out.
            if let Ok(newer) = target.cast::<IDWriteBitmapRenderTarget1>() {
                newer.SetTextAntialiasMode(DWRITE_TEXT_ANTIALIAS_MODE_GRAYSCALE)?;
            }
            let _ = PatBlt(target.GetMemoryDC(), 0, 0, width, height, BLACKNESS);
            let page = Page { target: &target, plain: &self.plain };
            let origin = (at.0 as f32 - left as f32, at.1 as f32 - top as f32);
            layout.Draw(Some((&raw const page).cast()), &self.renderer, origin.0, origin.1)?;
            // Into a bitmap of our own, whose rows surely go from the top.
            let mut copy = Bitmap::new(width, height)?;
            BitBlt(copy.context(), 0, 0, width, height, Some(target.GetMemoryDC()), 0, 0, SRCCOPY)?;
            let _ = GdiFlush();
            let covered = copy.pixels().iter().map(|pixel| covered(*pixel)).collect();
            Ok(Mask { left, top, width: width as usize, height: height as usize, covered })
        }
    }
}

fn covered(pixel: u32) -> f32 {
    ((pixel >> 16 & 0xFF) + (pixel >> 8 & 0xFF) + (pixel & 0xFF)) as f32 / 765.0
}

fn weight(weight: Weight) -> DWRITE_FONT_WEIGHT {
    match weight {
        Weight::Regular => DWRITE_FONT_WEIGHT_NORMAL,
        Weight::Medium => DWRITE_FONT_WEIGHT_MEDIUM,
        Weight::SemiBold => DWRITE_FONT_WEIGHT_SEMI_BOLD,
        Weight::Bold => DWRITE_FONT_WEIGHT_BOLD,
        Weight::Black => DWRITE_FONT_WEIGHT_BLACK,
    }
}

fn metrics(layout: &IDWriteTextLayout) -> Result<DWRITE_TEXT_METRICS> {
    let mut metrics = DWRITE_TEXT_METRICS::default();
    // SAFETY: Windows only writes the structure.
    unsafe { layout.GetMetrics(&mut metrics) }?;
    Ok(metrics)
}

/// Where one text is drawn. DirectWrite carries a pointer to it from `write` to the renderer.
struct Page<'a> {
    target: &'a IDWriteBitmapRenderTarget,
    plain: &'a IDWriteRenderingParams,
}

/// DirectWrite lays the letters out and calls it for every run of them.
struct Renderer;

implement_decl! {
    impl Renderer as Renderer_Impl: [IDWriteTextRenderer]
}

impl IDWritePixelSnapping_Impl for Renderer_Impl {
    fn IsPixelSnappingDisabled(&self, _page: *const c_void) -> Result<BOOL> {
        Ok(false.into())
    }

    fn GetCurrentTransform(&self, _page: *const c_void, transform: *mut DWRITE_MATRIX) -> Result<()> {
        // SAFETY: DirectWrite gives a place for one matrix.
        unsafe { transform.write(DWRITE_MATRIX { m11: 1.0, m12: 0.0, m21: 0.0, m22: 1.0, dx: 0.0, dy: 0.0 }) };
        Ok(())
    }

    fn GetPixelsPerDip(&self, _page: *const c_void) -> Result<f32> {
        // The layout is made in pixels already.
        Ok(1.0)
    }
}

impl IDWriteTextRenderer_Impl for Renderer_Impl {
    fn DrawGlyphRun(
        &self,
        page: *const c_void,
        x: f32,
        y: f32,
        mode: DWRITE_MEASURING_MODE,
        run: *const DWRITE_GLYPH_RUN,
        _description: *const DWRITE_GLYPH_RUN_DESCRIPTION,
        _effect: Ref<IUnknown>,
    ) -> Result<()> {
        // SAFETY: `write` has given this pointer to Draw, which calls here before it returns.
        unsafe {
            let page = &*page.cast::<Page>();
            page.target.DrawGlyphRun(x, y, mode, run, page.plain, COLORREF(0x00FF_FFFF), None)
        }
    }

    fn DrawUnderline(&self, _: *const c_void, _: f32, _: f32, _: *const DWRITE_UNDERLINE, _: Ref<IUnknown>) -> Result<()> {
        Ok(())
    }

    fn DrawStrikethrough(
        &self,
        _: *const c_void,
        _: f32,
        _: f32,
        _: *const DWRITE_STRIKETHROUGH,
        _: Ref<IUnknown>,
    ) -> Result<()> {
        Ok(())
    }

    fn DrawInlineObject(
        &self,
        _: *const c_void,
        _: f32,
        _: f32,
        _: Ref<IDWriteInlineObject>,
        _: BOOL,
        _: BOOL,
        _: Ref<IUnknown>,
    ) -> Result<()> {
        Ok(())
    }
}
