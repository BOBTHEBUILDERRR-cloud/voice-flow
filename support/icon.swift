// Draws the app icon. Usage: swift icon.swift <output.iconset>
import AppKit

let out = CommandLine.arguments[1]
try FileManager.default.createDirectory(atPath: out, withIntermediateDirectories: true)
for points in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let px = points * scale, s = CGFloat(px) / 1024
        let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: px, pixelsHigh: px, bitsPerSample: 8, samplesPerPixel: 4,
                                   hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
        let tile = NSBezierPath(roundedRect: CGRect(x: 100 * s, y: 100 * s, width: 824 * s, height: 824 * s), xRadius: 186 * s, yRadius: 186 * s)
        NSGradient(starting: NSColor(srgbRed: 0.05, green: 0.24, blue: 0.25, alpha: 1), ending: NSColor(srgbRed: 0.04, green: 0.50, blue: 0.47, alpha: 1))!.draw(in: tile, angle: 90)
        NSColor(srgbRed: 0.90, green: 1, blue: 0.97, alpha: 1).setFill()
        for (i, h) in [200, 440, 310, 160, 76].enumerated() {
            let r = CGRect(x: (252 + CGFloat(i) * 111) * s, y: (512 - CGFloat(h) / 2) * s, width: 76 * s, height: CGFloat(h) * s)
            NSBezierPath(roundedRect: r, xRadius: 38 * s, yRadius: 38 * s).fill()
        }
        let name = "icon_\(points)x\(points)\(scale == 2 ? "@2x" : "").png"
        try rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: out + "/" + name))
    }
}
