import Foundation

public enum HelperClientError: LocalizedError, Equatable {
  case connectionFailed
  case timedOut
  case invalidReply
  case signatureRejected

  public var errorDescription: String? {
    switch self {
    case .connectionFailed:
      "Liddddd could not reach its helper."
    case .timedOut:
      "The helper did not respond."
    case .invalidReply:
      "The helper returned an invalid reply."
    case .signatureRejected:
      "This copy of Liddddd can’t talk to its helper. Install the official release."
    }
  }
}

public enum HelperReachability: Equatable {
  case reachable
  case busy
  case unreachable

  public init(isEnabled: Bool, statusError: Error?) {
    switch statusError as? HelperClientError {
    case .timedOut: self = .busy
    case .connectionFailed, .signatureRejected: self = .unreachable
    default: self = isEnabled ? .reachable : .unreachable
    }
  }
}
