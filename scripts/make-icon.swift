// Draws the icon in all the sizes that macOS wants: swift make-icon.swift icon.svg Tysha.iconset
// iconutil makes the .icns file out of that folder. Needs no Xcode.
import AppKit

guard CommandLine.arguments.count == 3, let icon = NSImage(contentsOfFile: CommandLine.arguments[1]) else {
    FileHandle.standardError.write(Data("usage: swift make-icon.swift icon.svg Tysha.iconset\n".utf8))
    exit(64)
}
let folder = URL(filePath: CommandLine.arguments[2])
try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)

for points in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let name = "icon_\(points)x\(points)\(scale == 2 ? "@2x" : "").png"
        try png(pixels: points * scale).write(to: folder.appending(path: name))
    }
}

func png(pixels: Int) -> Data {
    let context = CGContext(
        data: nil, width: pixels, height: pixels, bitsPerComponent: 8, bytesPerRow: 0,
        space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    let size = Double(pixels)
    // The shadow that Apple draws under its own icons.
    context.setShadow(
        offset: CGSize(width: 0, height: -size * 12 / 1024), blur: size * 28 / 1024,
        color: CGColor(gray: 0, alpha: 0.35))
    NSGraphicsContext.current = NSGraphicsContext(cgContext: context, flipped: false)
    icon.draw(in: NSRect(x: 0, y: 0, width: size, height: size))
    return NSBitmapImageRep(cgImage: context.makeImage()!).representation(using: .png, properties: [:])!
}
