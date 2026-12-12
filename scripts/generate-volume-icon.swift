import AppKit
import Foundation

// Makes the disk icon shown for the mounted DMG. It starts from the external
// drive icon that ships with macOS, turns its blue panel black, and replaces
// the panel's glyph with the app icon's five dots, so the drive itself keeps
// the system artwork's exact shape and shading.
// Run from the repository root:
//   swift scripts/generate-volume-icon.swift

let projectURL = URL(fileURLWithPath: FileManager.default.currentDirectoryPath)
let outputURL = projectURL.appendingPathComponent("Resources/LidddddVolume.icns")
let previewURL = projectURL.appendingPathComponent("Artwork/liddddd-volume.png")
let sourcePath =
  "/System/Library/CoreServices/CoreTypes.bundle/Contents/Resources/GenericAirDiskIcon.icns"

let representations: [(type: String, pixels: Int)] = [
  ("icp4", 16), ("icp5", 32), ("icp6", 64), ("ic07", 128),
  ("ic08", 256), ("ic09", 512), ("ic10", 1024),
]

guard let source = NSImage(contentsOfFile: sourcePath) else {
  FileHandle.standardError.write(Data("Could not read \(sourcePath)\n".utf8))
  exit(1)
}

// Panel geometry, measured on the 1024-pixel artwork (origin at the top left).
let panelTop = 45.0
let panelBottom = 655.0
func panelLeft(_ y: Double) -> Double { 167.0 - 0.0889 * (y - 80.0) }
func panelRight(_ y: Double) -> Double { 857.0 + 0.0889 * (y - 80.0) }

/// The black that replaces the panel's blue at a given height: a faint sheen
/// at the top, as on the original panel, falling to pure black.
func panelBlack(_ y: Double) -> Double {
  let t = min(max((y - panelTop) / (panelBottom - panelTop), 0), 1)
  return 34.0 * pow(1 - t, 1.6)
}

func render(pixels: Int) throws -> Data {
  let bytesPerRow = pixels * 4
  var buffer = [UInt8](repeating: 0, count: bytesPerRow * pixels)
  let scale = Double(pixels) / 1024.0
  var png = Data()

  try buffer.withUnsafeMutableBytes { raw in
    guard
      let context = CGContext(
        data: raw.baseAddress, width: pixels, height: pixels,
        bitsPerComponent: 8, bytesPerRow: bytesPerRow,
        space: CGColorSpace(name: CGColorSpace.sRGB)!,
        bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
      )
    else { throw CocoaError(.fileWriteUnknown) }

    // 1. The system drive, using the representation made for this size.
    var rect = CGRect(x: 0, y: 0, width: pixels, height: pixels)
    guard let image = source.cgImage(forProposedRect: &rect, context: nil, hints: nil) else {
      throw CocoaError(.fileReadCorruptFile)
    }
    context.interpolationQuality = .high
    context.draw(image, in: CGRect(x: 0, y: 0, width: pixels, height: pixels))

    // 2. Recolor the panel pixel by pixel. Blue saturation tells how much of a
    //    pixel is panel, so anti-aliased edges blend into the aluminium as before.
    let bytes = raw.bindMemory(to: UInt8.self)
    for row in 0..<pixels {
      let y = (Double(row) + 0.5) / scale
      guard y > panelTop - 6, y < panelBottom + 6 else { continue }
      let t = min(max((y - panelTop) / (panelBottom - panelTop), 0), 1)
      let referenceSaturation = 0.52 + 0.26 * t
      let panelRed = 108.0 - 68.0 * t
      let left = panelLeft(y)
      let right = panelRight(y)
      let black = panelBlack(y)

      for column in 0..<pixels {
        let offset = row * bytesPerRow + column * 4
        let alpha = Double(bytes[offset + 3])
        guard alpha > 0 else { continue }
        let x = (Double(column) + 0.5) / scale
        guard x > left - 6, x < right + 6 else { continue }

        let red = Double(bytes[offset]) * 255 / alpha
        let green = Double(bytes[offset + 1]) * 255 / alpha
        let blue = Double(bytes[offset + 2]) * 255 / alpha
        let highest = max(red, green, blue)
        let lowest = min(red, green, blue)
        let saturation = highest > 0 ? (highest - lowest) / highest : 0

        // Well inside the panel everything, including the white glyph, goes.
        // The forced region is inset and round-cornered so it never reaches
        // the panel's own rounded corners, which the saturation test handles.
        let inset = 9.0
        let corner = 44.0
        let innerLeft = left + inset
        let innerRight = right - inset
        let innerTop = panelTop + inset
        let innerBottom = panelBottom - inset
        var deepInside = x > innerLeft && x < innerRight && y > innerTop && y < innerBottom
        if deepInside {
          let nearestX = min(max(x, innerLeft + corner), innerRight - corner)
          let nearestY = min(max(y, innerTop + corner), innerBottom - corner)
          let distance = ((x - nearestX) * (x - nearestX) + (y - nearestY) * (y - nearestY))
            .squareRoot()
          deepInside = distance <= corner
        }
        var coverage = min(max((saturation - 0.12) / (referenceSaturation - 0.12), 0), 1)
        if deepInside { coverage = 1 }
        guard coverage > 0 else { continue }

        // What the aluminium under a partly covered pixel must have been.
        var metal = 205.0
        if coverage < 0.95 {
          metal = min(max((red - coverage * panelRed) / (1 - coverage), 150), 240)
        }
        let value = coverage * black + (1 - coverage) * metal
        let premultiplied = UInt8(max(0, min(255, value * alpha / 255)).rounded())
        bytes[offset] = premultiplied
        bytes[offset + 1] = premultiplied
        bytes[offset + 2] = premultiplied
      }
    }

    // 3. The app icon's five dots, in the same arrangement, kept circular.
    //    CGContext's origin is bottom left, so flip to the measured top-left space.
    context.translateBy(x: 0, y: CGFloat(pixels))
    context.scaleBy(x: CGFloat(scale), y: -CGFloat(scale))
    let dots: [(Double, Double)] = [
      (0.5 - 0.1676, 0.2566), (0.5 + 0.1676, 0.2566),
      (0.5 - 0.2712, 0.5754), (0.5 + 0.2712, 0.5754),
      (0.5, 0.7725),
    ]
    let height = panelBottom - panelTop
    let radius = (76.0 / 1024.0) * height * 1.08
    context.setFillColor(CGColor(srgbRed: 250 / 255, green: 248 / 255, blue: 1, alpha: 1))
    for (u, v) in dots {
      let y = panelTop + v * height
      let x = panelLeft(y) + u * (panelRight(y) - panelLeft(y))
      context.fillEllipse(
        in: CGRect(x: x - radius, y: y - radius, width: radius * 2, height: radius * 2))
    }

    guard let result = context.makeImage(),
      let data = NSBitmapImageRep(cgImage: result).representation(using: .png, properties: [:])
    else { throw CocoaError(.fileWriteUnknown) }
    png = data
  }
  return png
}

func bigEndianData(_ value: Int) -> Data {
  var integer = UInt32(value).bigEndian
  return withUnsafeBytes(of: &integer) { Data($0) }
}

var entries = Data()
for representation in representations {
  let png = try render(pixels: representation.pixels)
  entries.append(representation.type.data(using: .ascii)!)
  entries.append(bigEndianData(png.count + 8))
  entries.append(png)
  if representation.pixels == 1024 { try png.write(to: previewURL) }
}

var icon = Data("icns".utf8)
icon.append(bigEndianData(entries.count + 8))
icon.append(entries)
try icon.write(to: outputURL)
