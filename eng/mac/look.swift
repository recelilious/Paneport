// Counts the colours in the middle of each picture, so that an empty page shows without a look at it.
import Foundation
import CoreGraphics
import ImageIO

for path in CommandLine.arguments.dropFirst() {
    guard let source = CGImageSourceCreateWithURL(URL(fileURLWithPath: path) as CFURL, nil),
          let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
        print("colours: \(path) cannot be read")
        continue
    }
    let (width, height) = (image.width, image.height)
    var pixels = [UInt8](repeating: 0, count: width * height * 4)
    let context = CGContext(
        data: &pixels, width: width, height: height, bitsPerComponent: 8, bytesPerRow: width * 4,
        space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
    var counts: [UInt32: Int] = [:]
    for y in (height * 3 / 10)..<(height * 7 / 10) {
        for x in 0..<width {
            let at = (y * width + x) * 4
            counts[UInt32(pixels[at]) << 16 | UInt32(pixels[at + 1]) << 8 | UInt32(pixels[at + 2]), default: 0] += 1
        }
    }
    let most = counts.max { $0.value < $1.value }!
    let share = 100 * most.value / (width * (height * 7 / 10 - height * 3 / 10))
    print("colours: \((path as NSString).lastPathComponent) \(counts.count) in the middle, "
        + "\(share)% of it is \(String(most.key, radix: 16))")
}
