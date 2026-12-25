import Foundation

public enum LidddddConstants {
  public static let productName = "Liddddd"
  public static let appBundleIdentifier = "dev.jaewonlee.liddddd"
  public static let helperIdentifier = "dev.jaewonlee.liddddd.helper"
  public static let helperPlistName = "dev.jaewonlee.liddddd.helper.plist"
  public static let repositoryURL = URL(string: "https://github.com/leejaywon/liddddd")!
  public static let protocolVersion = 2
  public static let helperVersion = "1.1.0"
  public static let teamIdentifier = "5KN745Q8QY"

  // Local helper testing requires Developer ID signing on both binaries.
  public static func codeSigningRequirement(for identifier: String) -> String {
    "identifier \"\(identifier)\" and anchor apple generic"
      + " and certificate 1[field.1.2.840.113635.100.6.2.6] exists"
      + " and certificate leaf[field.1.2.840.113635.100.6.1.13] exists"
      + " and certificate leaf[subject.OU] = \"\(teamIdentifier)\""
  }

  public static let minimumDuration: TimeInterval = 15 * 60
  public static let maximumDuration: TimeInterval = 8 * 60 * 60
  public static let minimumBatteryFloor = 10
  public static let maximumBatteryFloor = 40

  public static let temperatureCutoffCelsius = 90.0
}
