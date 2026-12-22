// Draws the icon of Tysha.exe: swift windows-icon.swift icon.svg Tysha.ico
// Windows takes it from the file for Explorer, the Start menu, Settings → Apps and the taskbar, each in a size of its own.
import AppKit

guard CommandLine.arguments.count == 3, let icon = NSImage(contentsOfFile: CommandLine.arguments[1]) else {
    FileHandle.standardError.write(Data("usage: swift windows-icon.swift icon.svg Tysha.ico\n".utf8))
    exit(64)
}
// Or the size of 20 is the one of 16, stretched.
icon.cacheMode = .never

// 100 %, 125 %, 150 % and 200 % of a small and of a large icon, and the two large ones of Explorer.
let sizes = [16, 20, 24, 32, 40, 48, 64, 256]
let pictures = sizes.map { $0 == 256 ? png($0) : bitmap($0) }

var file = Data()
file.append(little: UInt16(0))
file.append(little: UInt16(1)) // an icon, not a cursor
file.append(little: UInt16(sizes.count))
var offset = 6 + 16 * sizes.count
for (size, picture) in zip(sizes, pictures) {
    file.append(contentsOf: [UInt8(size % 256), UInt8(size % 256), 0, 0]) // 0 means 256
    file.append(little: UInt16(1))
    file.append(little: UInt16(32))
    file.append(little: UInt32(picture.count))
    file.append(little: UInt32(offset))
    offset += picture.count
}
for picture in pictures { file.append(picture) }
try file.write(to: URL(filePath: CommandLine.arguments[2]))

func draw(_ pixels: Int) -> CGContext {
    let context = CGContext(
        data: nil, width: pixels, height: pixels, bitsPerComponent: 8, bytesPerRow: pixels * 4,
        space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    NSGraphicsContext.current = NSGraphicsContext(cgContext: context, flipped: false)
    // The tile is 824 of 1024, from 100 on, as macOS wants it. Windows has no such edge: with it the cat would be small.
    let edge = pixels < 48 ? 100.0 : 88.0
    let scale = Double(pixels) / (1024 - 2 * edge)
    icon.draw(in: NSRect(x: -edge * scale, y: -edge * scale, width: 1024 * scale, height: 1024 * scale))
    return context
}

func png(_ pixels: Int) -> Data {
    NSBitmapImageRep(cgImage: draw(pixels).makeImage()!).representation(using: .png, properties: [:])!
}

/// The small ones the old way, as a bitmap: every part of Windows reads that.
func bitmap(_ pixels: Int) -> Data {
    let context = draw(pixels)
    let bytes = context.data!.assumingMemoryBound(to: UInt8.self)
    var data = Data()
    data.append(little: UInt32(40))
    data.append(little: UInt32(pixels))
    data.append(little: UInt32(pixels * 2)) // together with the mask below
    data.append(little: UInt16(1))
    data.append(little: UInt16(32))
    for _ in 0..<6 { data.append(little: UInt32(0)) }
    // From the lowest line up, blue first, and the colours not multiplied by the alpha.
    for y in (0..<pixels).reversed() {
        for x in 0..<pixels {
            let pixel = bytes + (y * pixels + x) * 4
            let alpha = Int(pixel[3])
            let colour = { (part: Int) in alpha == 0 ? UInt8(0) : UInt8(min(255, (Int(pixel[part]) * 255 + alpha / 2) / alpha)) }
            data.append(contentsOf: [colour(2), colour(1), colour(0), pixel[3]])
        }
    }
    // The mask of the time before the alpha. Empty: the alpha says it all.
    data.append(Data(count: (pixels + 31) / 32 * 4 * pixels))
    return data
}

extension Data {
    mutating func append<Number: FixedWidthInteger>(little number: Number) {
        Swift.withUnsafeBytes(of: number.littleEndian) { append(contentsOf: $0) }
    }
}
