// swift-tools-version: 6.2
import PackageDescription

let package = Package(
    name: "VoiceFlow",
    platforms: [.macOS("26.0")],
    dependencies: [
        .package(url: "https://github.com/FluidInference/FluidAudio.git", exact: "0.18.8", traits: ["TTS"]),
    ],
    targets: [
        .executableTarget(name: "VoiceFlow", dependencies: ["FluidAudio"], swiftSettings: [.swiftLanguageMode(.v5)])
    ]
)
