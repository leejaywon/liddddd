import Darwin
import Foundation

struct CommandResult: Sendable {
  let terminationStatus: Int32
  let standardOutput: String
  let standardError: String
  let outputWasTruncated: Bool
}

enum CommandError: LocalizedError {
  case timedOut
  case failed

  var errorDescription: String? {
    switch self {
    case .timedOut: "The power command timed out."
    case .failed: "The power command failed."
    }
  }
}

enum CommandRunner {
  private static let captureLimit = 64 * 1024

  static func run(
    _ executable: String,
    arguments: [String],
    deadline: DispatchTime = .distantFuture
  ) throws -> CommandResult {
    guard executable.hasPrefix("/") else { throw CommandError.failed }
    let deadline = min(deadline, .now() + .seconds(2))
    guard DispatchTime.now() < deadline else { throw CommandError.timedOut }

    let process = Process()
    let outputPipe = Pipe()
    let errorPipe = Pipe()
    process.executableURL = URL(fileURLWithPath: executable)
    process.arguments = arguments
    process.environment = ["PATH": "/usr/bin:/bin:/usr/sbin:/sbin", "LC_ALL": "C"]
    process.standardOutput = outputPipe
    process.standardError = errorPipe

    var pipes = [outputPipe, errorPipe].map {
      pollfd(fd: $0.fileHandleForReading.fileDescriptor, events: Int16(POLLIN), revents: 0)
    }
    for pipe in pipes {
      let flags = fcntl(pipe.fd, F_GETFL)
      guard flags >= 0, fcntl(pipe.fd, F_SETFL, flags | O_NONBLOCK) == 0 else {
        throw CommandError.failed
      }
    }

    do {
      try process.run()
    } catch {
      throw CommandError.failed
    }
    defer {
      if process.isRunning {
        process.terminate()
        Thread.sleep(forTimeInterval: 0.25)
        if process.isRunning { kill(process.processIdentifier, SIGKILL) }
      }
    }

    var output = Data()
    var error = Data()
    var outputWasTruncated = false
    var buffer = [UInt8](repeating: 0, count: 16 * 1024)
    while true {
      let now = DispatchTime.now()
      guard now < deadline else { throw CommandError.timedOut }

      let running = process.isRunning
      if running {
        let remaining = (deadline.uptimeNanoseconds - now.uptimeNanoseconds) / 1_000_000
        let ready = poll(&pipes, nfds_t(pipes.count), Int32(min(50, remaining)))
        if ready < 0, errno != EINTR { throw CommandError.failed }
      }

      let readOutput = try drain(
        &pipes[0], into: &output, buffer: &buffer, truncated: &outputWasTruncated)
      let readError = try drain(
        &pipes[1], into: &error, buffer: &buffer, truncated: &outputWasTruncated)
      if !running, !readOutput, !readError { break }
    }

    return CommandResult(
      terminationStatus: process.terminationStatus,
      standardOutput: String(decoding: output, as: UTF8.self),
      standardError: String(decoding: error, as: UTF8.self),
      outputWasTruncated: outputWasTruncated
    )
  }

  private static func drain(
    _ pipe: inout pollfd,
    into capture: inout Data,
    buffer: inout [UInt8],
    truncated: inout Bool
  ) throws -> Bool {
    guard pipe.fd >= 0 else { return false }
    let count = buffer.withUnsafeMutableBytes { read(pipe.fd, $0.baseAddress, $0.count) }
    if count == 0 {
      pipe.fd = -1
      return false
    }
    if count < 0 {
      if errno == EAGAIN || errno == EINTR { return false }
      throw CommandError.failed
    }
    let saved = min(count, captureLimit - capture.count)
    capture.append(contentsOf: buffer.prefix(saved))
    truncated = truncated || saved < count
    return true
  }
}
