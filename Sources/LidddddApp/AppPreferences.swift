import Foundation

enum AppPreferences {
  private enum Key {
    static let duration = "selectedDuration"
    static let batteryFloor = "selectedBatteryFloor"
  }

  static let durationChoices = [
    (minutes: 15, title: "15 minutes"),
    (minutes: 30, title: "30 minutes"),
    (minutes: 60, title: "1 hour"),
    (minutes: 120, title: "2 hours"),
    (minutes: 180, title: "3 hours"),
    (minutes: 240, title: "4 hours"),
    (minutes: 480, title: "8 hours"),
  ]
  static let batteryFloorChoices = [10, 20, 30, 40]

  static var duration: TimeInterval {
    get {
      let stored = UserDefaults.standard.double(forKey: Key.duration)
      return durationChoices.contains { TimeInterval($0.minutes * 60) == stored }
        ? stored : 4 * 60 * 60
    }
    set { UserDefaults.standard.set(newValue, forKey: Key.duration) }
  }

  static var batteryFloor: Int {
    get {
      let stored = UserDefaults.standard.double(forKey: Key.batteryFloor)
      return batteryFloorChoices.first { Double($0) == stored } ?? 20
    }
    set { UserDefaults.standard.set(newValue, forKey: Key.batteryFloor) }
  }
}
