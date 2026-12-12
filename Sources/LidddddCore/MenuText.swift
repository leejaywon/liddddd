import Foundation

public enum MenuText {
  public static func countdown(
    remainingSeconds: TimeInterval,
    now: Date,
    locale: Locale = .current,
    timeZone: TimeZone = .current
  ) -> String? {
    guard let minutes = Int(exactly: ceil(remainingSeconds / 60)) else { return nil }
    guard remainingSeconds >= 60 else { return "Stops in less than 1 min" }

    let hours = minutes / 60
    let remainder = minutes % 60
    let remaining: String
    if hours == 0 {
      remaining = "\(minutes) min"
    } else if remainder == 0 {
      remaining = "\(hours) hr"
    } else {
      remaining = "\(hours) hr \(remainder) min"
    }

    let formatter = DateFormatter()
    formatter.locale = locale
    formatter.timeZone = timeZone
    formatter.timeStyle = .short
    let time = formatter.string(from: now.addingTimeInterval(remainingSeconds))
    return "Stops at \(time) · \(remaining) left"
  }

  public static func stopReason(_ reason: String?, batteryFloor: Int?) -> String? {
    switch reason {
    case "expired": "Stopped: time limit reached"
    case "batteryFloor":
      batteryFloor.map { "Stopped: battery reached \($0)%" } ?? "Stopped: battery was low"
    case "batteryUnavailable": "Stopped: battery level could not be read"
    case "rebooted": "Stopped: your Mac restarted"
    case "sleepSettingChanged": "Stopped: another app changed the sleep setting"
    case "thermalSerious", "thermalCritical", "temperatureLimit": "Stopped: your Mac got too hot"
    case "stateCorrupted": "Stopped: saved session was damaged"
    default: nil
    }
  }
}
