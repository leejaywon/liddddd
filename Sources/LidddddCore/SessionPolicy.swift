import Foundation

public struct SessionRecord: Codable, Equatable, Sendable {
  public var batteryFloor: Int
  public var bootSessionIdentifier: String
  // These keys identify sleep-inclusive deadlines. Older uptime-based
  // records fail decoding and enter the helper's sleep recovery path.
  public var startBootSeconds: TimeInterval
  public var endBootSeconds: TimeInterval
  public var pendingStopReason: StopReason?

  public init(
    batteryFloor: Int,
    bootSessionIdentifier: String,
    startBootSeconds: TimeInterval,
    endBootSeconds: TimeInterval,
    pendingStopReason: StopReason? = nil
  ) {
    self.batteryFloor = batteryFloor
    self.bootSessionIdentifier = bootSessionIdentifier
    self.startBootSeconds = startBootSeconds
    self.endBootSeconds = endBootSeconds
    self.pendingStopReason = pendingStopReason
  }
}

public struct StopEvent: Codable, Equatable, Sendable {
  public var reason: StopReason
  public var stoppedAt: Date
  public var batteryFloor: Int?

  public init(reason: StopReason, stoppedAt: Date, batteryFloor: Int? = nil) {
    self.reason = reason
    self.stoppedAt = stoppedAt
    self.batteryFloor = batteryFloor
  }
}

public enum SafetyThermalState: String, Codable, Equatable, Sendable {
  case nominal
  case fair
  case serious
  case critical
  case unknown
}

public enum StopReason: String, Codable, Equatable, Sendable {
  case user
  case expired
  case batteryFloor
  case batteryUnavailable
  case rebooted
  case sleepSettingChanged
  case thermalSerious
  case thermalCritical
  case temperatureLimit
  case stateCorrupted
  case startFailed
  case helperShutdown
}

public enum SafetyDecision: Equatable, Sendable {
  case continueSession
  case stop(StopReason)
}

public enum SessionPolicy {
  public struct BatteryMonitor: Sendable {
    public private(set) var consecutiveFailures = 0

    public init() {}

    public mutating func observe(_ percent: Int?) {
      consecutiveFailures = percent == nil ? min(consecutiveFailures + 1, 3) : 0
    }
  }

  public static func ownership(
    sleepSetting: SleepSetting,
    hasManagedSession: Bool
  ) -> SleepOwnership {
    switch sleepSetting {
    case .disabled: hasManagedSession ? .managed : .external
    case .enabled: .normal
    case .unknown: .unknown
    }
  }

  public static func validate(duration: TimeInterval, batteryFloor: Int) throws {
    guard duration >= LidddddConstants.minimumDuration,
      duration <= LidddddConstants.maximumDuration
    else {
      throw PolicyError.invalidDuration
    }

    guard isValidBatteryFloor(batteryFloor) else {
      throw PolicyError.invalidBatteryFloor
    }
  }

  public static func isValidRecord(_ record: SessionRecord) -> Bool {
    let start = record.startBootSeconds
    guard isValidBatteryFloor(record.batteryFloor),
      !record.bootSessionIdentifier.isEmpty, record.bootSessionIdentifier.utf8.count <= 64,
      start.isFinite, start >= 0, record.endBootSeconds.isFinite
    else { return false }
    return record.endBootSeconds >= start + LidddddConstants.minimumDuration
      && record.endBootSeconds <= start + LidddddConstants.maximumDuration
      && record.endBootSeconds > start
  }

  private static func isValidBatteryFloor(_ floor: Int) -> Bool {
    (LidddddConstants.minimumBatteryFloor...LidddddConstants.maximumBatteryFloor).contains(floor)
  }

  public static func remainingSeconds(for record: SessionRecord, bootSeconds: TimeInterval)
    -> TimeInterval
  {
    max(0, record.endBootSeconds - bootSeconds)
  }

  public static func evaluate(
    record: SessionRecord,
    bootSeconds: TimeInterval,
    batteryPercent: Int?,
    batteryMonitor: BatteryMonitor,
    bootSessionIdentifier: String?,
    sleepSetting: SleepSetting,
    thermalState: SafetyThermalState,
    temperatureCelsius: Double?
  ) -> SafetyDecision {
    if let pendingStopReason = record.pendingStopReason {
      return .stop(pendingStopReason)
    }
    guard record.bootSessionIdentifier == bootSessionIdentifier else {
      return .stop(.rebooted)
    }
    if record.endBootSeconds > bootSeconds + LidddddConstants.maximumDuration {
      return .stop(.stateCorrupted)
    }
    if sleepSetting == .enabled {
      return .stop(.sleepSettingChanged)
    }
    guard bootSeconds < record.endBootSeconds else {
      return .stop(.expired)
    }
    if batteryPercent == nil, batteryMonitor.consecutiveFailures >= 3 {
      return .stop(.batteryUnavailable)
    }
    if let batteryPercent, batteryPercent <= record.batteryFloor {
      return .stop(.batteryFloor)
    }
    if thermalState == .critical {
      return .stop(.thermalCritical)
    }
    if thermalState == .serious {
      return .stop(.thermalSerious)
    }
    return temperatureCelsius.map(evaluateTemperature) ?? .continueSession
  }

  public static func evaluateTemperature(temperatureCelsius: Double) -> SafetyDecision {
    temperatureCelsius >= LidddddConstants.temperatureCutoffCelsius
      ? .stop(.temperatureLimit) : .continueSession
  }
}

public enum PolicyError: LocalizedError, Equatable {
  case invalidDuration
  case invalidBatteryFloor

  public var errorDescription: String? {
    switch self {
    case .invalidDuration:
      "Duration must be between 15 minutes and 8 hours."
    case .invalidBatteryFloor:
      "Battery floor must be between 10% and 30%."
    }
  }
}
