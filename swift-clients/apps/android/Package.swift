// swift-tools-version: 6.1
// This is a Skip (https://skip.dev) package.
import PackageDescription

let package = Package(
    name: "voucha-android",
    defaultLocalization: "en",
    platforms: [.iOS(.v17), .macOS(.v14)],
    products: [
        .library(name: "VouchaAndroid", type: .dynamic, targets: ["VouchaAndroid"])
    ],
    dependencies: [
        .package(path: "../../core"),
        .package(path: "../../ui"),
        .package(path: "../../test-support"),
        .package(url: "https://github.com/skiptools/skip.git", exact: "1.9.27"),
        .package(url: "https://github.com/skiptools/skip-fuse-ui.git", from: "1.0.0"),
        // Skip 1.9.13's generated async bridges use BridgedJob from SkipBridge 0.18.0.
        .package(url: "https://github.com/skiptools/skip-bridge.git", from: "0.18.0"),
        .package(url: "https://github.com/skiptools/skip-keychain.git", exact: "0.3.4")
    ],
    targets: [
        .target(name: "VouchaAndroid", dependencies: [
            .product(name: "VouchaCore", package: "core"),
            .product(name: "VouchaAPI", package: "core"),
            .product(name: "VouchaAuth", package: "core"),
            .product(name: "VouchaModels", package: "core"),
            .product(name: "VouchaLocalization", package: "ui"),
            .product(name: "SkipFuseUI", package: "skip-fuse-ui"),
            .product(name: "SkipKeychain", package: "skip-keychain")
        ], resources: [.process("Resources")], plugins: [.plugin(name: "skipstone", package: "skip")]),
        .testTarget(name: "VouchaAndroidTests", dependencies: [
            "VouchaAndroid",
            .product(name: "VouchaCore", package: "core"),
            .product(name: "VouchaAPI", package: "core"),
            .product(name: "VouchaModels", package: "core"),
            .product(name: "VouchaLocalization", package: "ui"),
            .product(name: "VouchaTestSupport", package: "test-support")
        ])
    ]
)
