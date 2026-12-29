// swift-tools-version: 6.2
import PackageDescription

let package = Package(
    name: "VoiceFlow",
    platforms: [.macOS("26.0")],
    targets: [
        .executableTarget(name: "VoiceFlow", swiftSettings: [.swiftLanguageMode(.v5)])
    ]
)
