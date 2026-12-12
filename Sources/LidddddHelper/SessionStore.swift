import Darwin
import Foundation
import LidddddCore

enum StoredSession {
  case active(SessionRecord)
  case restore(StopReason)

  var pendingStopReason: StopReason? {
    switch self {
    case .active(let record): record.pendingStopReason
    case .restore(let reason): reason
    }
  }
}

enum SessionLoad {
  case missing
  case stored(StoredSession)
  case corrupt
}

struct SessionStore {
  static let defaultDirectory = URL(
    fileURLWithPath: "/Library/Application Support/Liddddd",
    isDirectory: true
  )

  private struct RestoreRecord: Codable {
    let restoreReason: StopReason
  }

  private enum FileContents {
    case missing
    case corrupt
    case data(Data)
  }

  private let directory: URL
  private let owner: uid_t
  private let stateName = "active-session.json"
  private let lastStopName = "last-stop.json"
  private let maxRecordSize = 16 * 1024

  init(directory: URL = Self.defaultDirectory, owner: uid_t = 0) {
    self.directory = directory
    self.owner = owner
  }

  // Missing, malformed, and inaccessible state have different recovery paths.
  // Filesystem errors throw instead of being reported as missing or corrupt.
  func load() throws -> SessionLoad {
    switch try readFile(stateName) {
    case .missing: return .missing
    case .corrupt: return .corrupt
    case .data(let data):
      let decoder = JSONDecoder()
      if let record = try? decoder.decode(SessionRecord.self, from: data),
        SessionPolicy.isValidRecord(record)
      {
        return .stored(.active(record))
      }
      if let record = try? decoder.decode(RestoreRecord.self, from: data) {
        return .stored(.restore(record.restoreReason))
      }
      return .corrupt
    }
  }

  func save(_ session: StoredSession) throws {
    let encoder = JSONEncoder()
    let data: Data
    switch session {
    case .active(let record): data = try encoder.encode(record)
    case .restore(let reason): data = try encoder.encode(RestoreRecord(restoreReason: reason))
    }
    try writeFile(stateName, data: data)
  }

  func clear() throws {
    try removeFile(stateName)
  }

  func loadLastStop() throws -> StopEvent? {
    guard case .data(let data) = try readFile(lastStopName) else { return nil }
    return try JSONDecoder().decode(StopEvent.self, from: data)
  }

  func saveLastStop(_ event: StopEvent) throws {
    try writeFile(lastStopName, data: JSONEncoder().encode(event))
  }

  func clearLastStop() throws {
    try removeFile(lastStopName)
  }

  func removeDirectoryIfEmpty() throws {
    try withDirectory { directoryFD in
      let names = try FileManager.default.contentsOfDirectory(atPath: directory.path)
      let temporaryPrefixes = [".\(stateName).", ".\(lastStopName)."]
      for name in names {
        let isTemporary = temporaryPrefixes.contains { prefix in
          name.hasPrefix(prefix) && UUID(uuidString: String(name.dropFirst(prefix.count))) != nil
        }
        if isTemporary, unlinkat(directoryFD, name, 0) != 0, errno != ENOENT {
          throw StoreError.inaccessible
        }
      }
    }
    if rmdir(directory.path) != 0, errno != ENOENT, errno != ENOTEMPTY {
      throw StoreError.inaccessible
    }
  }

  private func withDirectory<T>(_ operation: (Int32) throws -> T) throws -> T {
    if mkdir(directory.path, 0o700) != 0, errno != EEXIST { throw StoreError.inaccessible }
    let fd = open(directory.path, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC)
    guard fd >= 0 else { throw StoreError.inaccessible }
    defer { close(fd) }

    var info = stat()
    guard fstat(fd, &info) == 0, info.st_uid == owner else { throw StoreError.inaccessible }
    if info.st_mode & 0o7777 != 0o700, fchmod(fd, 0o700) != 0 {
      throw StoreError.inaccessible
    }
    do {
      return try operation(fd)
    } catch {
      throw StoreError.inaccessible
    }
  }

  private func readFile(_ name: String) throws -> FileContents {
    try withDirectory { directoryFD in
      let fd = openat(directoryFD, name, O_RDONLY | O_NOFOLLOW | O_NONBLOCK | O_CLOEXEC)
      if fd < 0 {
        switch errno {
        case ENOENT: return .missing
        case ELOOP: return .corrupt
        default: throw StoreError.inaccessible
        }
      }
      let file = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
      var info = stat()
      guard fstat(fd, &info) == 0 else { throw StoreError.inaccessible }
      guard info.st_mode & S_IFMT == S_IFREG, info.st_uid == owner,
        info.st_size <= maxRecordSize
      else { return .corrupt }
      guard let data = try file.read(upToCount: maxRecordSize + 1),
        data.count <= maxRecordSize
      else { return .corrupt }
      return .data(data)
    }
  }

  private func writeFile(_ name: String, data: Data) throws {
    try withDirectory { directoryFD in
      let temporaryName = ".\(name).\(UUID().uuidString)"
      let fd = openat(
        directoryFD, temporaryName, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0o600)
      guard fd >= 0 else { throw StoreError.inaccessible }
      let file = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
      defer { unlinkat(directoryFD, temporaryName, 0) }

      guard fchmod(fd, 0o600) == 0 else { throw StoreError.inaccessible }
      try file.write(contentsOf: data)
      try file.synchronize()
      guard renameat(directoryFD, temporaryName, directoryFD, name) == 0,
        fsync(directoryFD) == 0
      else { throw StoreError.inaccessible }
    }
  }

  private func removeFile(_ name: String) throws {
    try withDirectory { directoryFD in
      if unlinkat(directoryFD, name, 0) != 0, errno != ENOENT {
        throw StoreError.inaccessible
      }
      guard fsync(directoryFD) == 0 else { throw StoreError.inaccessible }
    }
  }
}

enum StoreError: LocalizedError {
  case inaccessible

  var errorDescription: String? { "The helper could not access its saved state." }
}
