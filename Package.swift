// swift-tools-version: 6.1

import PackageDescription

let package = Package(
    name: "Tysha",
    platforms: [.macOS(.v15)],
    targets: [
        // The program: everything that touches macOS and Discord.
        .executableTarget(name: "Tysha", dependencies: ["TyshaCore"]),
        // The logic: no Core Audio and no Accessibility here, so tests need neither Claude nor Discord.
        .target(name: "TyshaCore"),
        .testTarget(name: "TyshaCoreTests", dependencies: ["TyshaCore"]),
    ]
)
