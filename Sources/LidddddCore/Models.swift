import Foundation

public enum SleepOwnership: String, Codable, Sendable {
  case normal
  case managed
  case external
  case unknown
}

public struct HelperStatus: Codable, Equatable, Sendable {
  public var ownership: SleepOwnership
  public var isActive: Bool
  public var hasInternalBattery: Bool
  public var remainingSeconds: TimeInterval?
  public var endDate: Date?
  public var batteryPercent: Int?
  public var batteryFloor: Int?
  public var lastStopReason: String?
  public var lastStopBatteryFloor: Int?
  public var temperatureCelsius: Double?

  public init(
    ownership: SleepOwnership,
    isActive: Bool,
    hasInternalBattery: Bool,
    remainingSeconds: TimeInterval? = nil,
    endDate: Date? = nil,
    batteryPercent: Int? = nil,
    batteryFloor: Int? = nil,
    lastStopReason: String? = nil,
    lastStopBatteryFloor: Int? = nil,
    temperatureCelsius: Double? = nil
  ) {
    self.ownership = ownership
    self.isActive = isActive
    self.hasInternalBattery = hasInternalBattery
    self.remainingSeconds = remainingSeconds
    self.endDate = endDate
    self.batteryPercent = batteryPercent
    self.batteryFloor = batteryFloor
    self.lastStopReason = lastStopReason
    self.lastStopBatteryFloor = lastStopBatteryFloor
    self.temperatureCelsius = temperatureCelsius
  }
}

public struct HelperReply: Codable, Sendable {
  public var success: Bool
  public var status: HelperStatus
  public var message: String?
  public var protocolVersion: Int
  public var helperVersion: String
  // Assigned in the client so callers can order replies across XPC connections.
  public var requestSequence: UInt64? = nil

  private enum CodingKeys: String, CodingKey {
    case success, status, message, protocolVersion, helperVersion
  }

  public init(
    success: Bool,
    status: HelperStatus,
    message: String? = nil,
    protocolVersion: Int = LidddddConstants.protocolVersion,
    helperVersion: String = LidddddConstants.helperVersion
  ) {
    self.success = success
    self.status = status
    self.message = message
    self.protocolVersion = protocolVersion
    self.helperVersion = helperVersion
  }
}

public struct HelperReplyEnvelope: Decodable, Sendable {
  public let protocolVersion: Int
  public let helperVersion: String
}

// The acknowledgement fields predate protocol v2 and are independent of the
// status schema. Use them only for operations that must work across versions.
public struct HelperAcknowledgement: Decodable, Sendable {
  public let success: Bool
  public let message: String?
}

public enum HelperReplyError: LocalizedError {
  case updateRequired(HelperReplyEnvelope)

  public var errorDescription: String? { "Liddddd needs to update its helper." }
}

public enum HelperCodec {
  public static func encode(_ reply: HelperReply) -> Data {
    (try? JSONEncoder().encode(reply)) ?? Data()
  }

  public static func decode(_ data: Data) throws -> HelperReply {
    let decoder = JSONDecoder()
    let envelope = try decoder.decode(HelperReplyEnvelope.self, from: data)
    guard envelope.protocolVersion == LidddddConstants.protocolVersion,
      envelope.helperVersion == LidddddConstants.helperVersion
    else {
      throw HelperReplyError.updateRequired(envelope)
    }
    return try decoder.decode(HelperReply.self, from: data)
  }
}
