public enum SleepSetting: Equatable, Sendable {
  case disabled
  case enabled
  case unknown
}

public enum PowerSettingsParser {
  public static func sleepSetting(in output: String) -> SleepSetting {
    let lines = output.split(whereSeparator: \.isNewline)
      .map { $0.split(whereSeparator: \.isWhitespace) }
      .filter { !$0.isEmpty }
    var explicitSetting: SleepSetting?
    var hasSystemSettings = false
    var inCurrentSettings = false
    var hasSleepTimer = false

    for fields in lines {
      if fields == ["System-wide", "power", "settings:"] {
        guard !hasSystemSettings, !inCurrentSettings else { return .unknown }
        hasSystemSettings = true
      } else if fields == ["Currently", "in", "use:"] {
        guard !inCurrentSettings else { return .unknown }
        inCurrentSettings = true
      } else if fields.first?.lowercased() == "sleepdisabled" {
        guard explicitSetting == nil, fields.count == 2 else { return .unknown }
        switch fields.last {
        case "0": explicitSetting = .enabled
        case "1": explicitSetting = .disabled
        default: return .unknown
        }
      } else {
        guard hasSystemSettings || inCurrentSettings, fields.count >= 2 else { return .unknown }
        if inCurrentSettings, fields.first == "sleep" {
          let hasAssertionList =
            fields.count > 2 && fields[2].hasPrefix("(")
            && fields.last?.hasSuffix(")") == true
          guard !hasSleepTimer, let minutes = Int(fields[1]), minutes >= 0,
            fields.count == 2 || hasAssertionList
          else { return .unknown }
          hasSleepTimer = true
        }
      }
    }

    // pmset omits SleepDisabled when unset. A current-settings section with a
    // valid sleep timer confirms that default; empty or incomplete output does not.
    return explicitSetting ?? (hasSleepTimer ? .enabled : .unknown)
  }
}
