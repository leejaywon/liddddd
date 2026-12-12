@preconcurrency import Foundation
import LidddddCore
import Security

final class HelperClient: @unchecked Sendable {
  typealias Completion<Reply: Sendable> = @MainActor @Sendable (Result<Reply, Error>) -> Void

  private final class CompletionGate<Reply: Sendable>: @unchecked Sendable {
    private let lock = NSLock()
    private var didFinish = false
    private let connection: NSXPCConnection
    private let completion: Completion<Reply>
    private let timer = DispatchSource.makeTimerSource(queue: .global(qos: .utility))

    init(connection: NSXPCConnection, completion: @escaping Completion<Reply>) {
      self.connection = connection
      self.completion = completion
    }

    func armTimeout(after seconds: TimeInterval) {
      timer.schedule(deadline: .now() + seconds)
      timer.setEventHandler { self.finish(.failure(HelperClientError.timedOut)) }
      timer.activate()
    }

    func finish(_ result: @autoclosure () -> Result<Reply, Error>) {
      lock.lock()
      guard !didFinish else {
        lock.unlock()
        return
      }
      didFinish = true
      lock.unlock()

      timer.cancel()
      connection.invalidate()
      let result = result()
      HelperClient.deliver(result, to: completion)
    }
  }

  // A failed start can need both a bounded write and read-back to roll back.
  private let requestTimeout: TimeInterval = 55
  private let sequenceLock = NSLock()
  private var sequence: UInt64 = 0

  private static let currentSignatureIsRejected: Bool = {
    let requirementString = LidddddConstants.codeSigningRequirement(
      for: LidddddConstants.appBundleIdentifier
    )
    var requirement: SecRequirement?
    guard
      SecRequirementCreateWithString(requirementString as CFString, [], &requirement)
        == errSecSuccess, let requirement
    else { return false }
    var code: SecCode?
    let copyStatus = SecCodeCopySelf([], &code)
    if copyStatus == errSecCSUnsigned { return true }
    guard copyStatus == errSecSuccess, let code else { return false }
    let status = SecCodeCheckValidity(code, [], requirement)
    return status == errSecCSUnsigned || status == errSecCSReqFailed
  }()

  func status(completion: @escaping Completion<HelperReply>) {
    requestStatus(
      { proxy, reply in proxy.status(withReply: reply) },
      timeout: 5,
      completion: completion
    )
  }

  func start(
    duration: TimeInterval,
    batteryFloor: Int,
    completion: @escaping Completion<HelperReply>
  ) {
    requestStatus(
      { proxy, reply in
        proxy.start(
          durationSeconds: duration,
          batteryFloor: batteryFloor,
          withReply: reply
        )
      },
      completion: completion
    )
  }

  func stop(completion: @escaping Completion<HelperReply>) {
    requestStatus({ proxy, reply in proxy.stop(withReply: reply) }, completion: completion)
  }

  func restoreNormalSleep(completion: @escaping Completion<HelperReply>) {
    requestStatus(
      { proxy, reply in proxy.restoreNormalSleep(withReply: reply) }, completion: completion)
  }

  func confirmStop(completion: @escaping Completion<HelperAcknowledgement>) {
    requestAcknowledgement(
      { proxy, reply in proxy.stop(withReply: reply) }, completion: completion)
  }

  func prepareForRemoval(completion: @escaping Completion<HelperAcknowledgement>) {
    requestAcknowledgement(
      { proxy, reply in proxy.prepareForRemoval(withReply: reply) }, completion: completion)
  }

  private typealias Operation = @Sendable (LidddddHelperProtocol, @escaping (Data) -> Void) -> Void

  private func requestStatus(
    _ operation: Operation,
    timeout: TimeInterval? = nil,
    completion: @escaping Completion<HelperReply>
  ) {
    let requestSequence = sequenceLock.withLock {
      sequence += 1
      return sequence
    }
    request(operation, timeout: timeout ?? requestTimeout, decode: { data in
      var reply = try HelperCodec.decode(data)
      reply.requestSequence = requestSequence
      return reply
    }, completion: completion)
  }

  private func requestAcknowledgement(
    _ operation: Operation,
    completion: @escaping Completion<HelperAcknowledgement>
  ) {
    request(operation, timeout: requestTimeout, decode: { data in
      try JSONDecoder().decode(HelperAcknowledgement.self, from: data)
    }, completion: completion)
  }

  private func request<Reply: Sendable>(
    _ operation: Operation,
    timeout: TimeInterval,
    decode: @escaping @Sendable (Data) throws -> Reply,
    completion: @escaping Completion<Reply>
  ) {
    if Self.currentSignatureIsRejected {
      Self.deliver(.failure(HelperClientError.signatureRejected), to: completion)
      return
    }

    let connection = NSXPCConnection(
      machServiceName: LidddddConstants.helperIdentifier,
      options: .privileged
    )
    connection.remoteObjectInterface = NSXPCInterface(with: LidddddHelperProtocol.self)
    connection.setCodeSigningRequirement(
      LidddddConstants.codeSigningRequirement(for: LidddddConstants.helperIdentifier)
    )
    let completionGate = CompletionGate(connection: connection, completion: completion)
    completionGate.armTimeout(after: timeout)

    let errorHandler: @Sendable (Error) -> Void = { error in
      let error = error as NSError
      let failure: HelperClientError
      switch (error.domain, error.code) {
      case (NSCocoaErrorDomain, NSXPCConnectionCodeSigningRequirementFailure):
        failure = .signatureRejected
      case (NSCocoaErrorDomain, NSXPCConnectionReplyInvalid):
        failure = .invalidReply
      default:
        failure = .connectionFailed
      }
      completionGate.finish(.failure(failure))
    }

    guard
      let proxy = connection.remoteObjectProxyWithErrorHandler(errorHandler)
        as? LidddddHelperProtocol
    else {
      completionGate.finish(.failure(HelperClientError.connectionFailed))
      return
    }

    connection.activate()
    operation(proxy) { data in
      completionGate.finish(Result { try decode(data) })
    }
  }

  private static func deliver<Reply: Sendable>(
    _ result: Result<Reply, Error>, to completion: @escaping Completion<Reply>
  ) {
    // Status replies must be applied while AppKit is tracking the menu.
    let runLoop = CFRunLoopGetMain()
    CFRunLoopPerformBlock(runLoop, CFRunLoopMode.commonModes.rawValue) {
      MainActor.assumeIsolated { completion(result) }
    }
    CFRunLoopWakeUp(runLoop)
  }
}
