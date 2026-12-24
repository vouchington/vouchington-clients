// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "VouchaTestSupport",
    platforms: [
        .macOS(.v14),
        .iOS(.v17)
    ],
    products: [
        .library(name: "VouchaTestSupport", targets: ["VouchaTestSupport"])
    ],
    targets: [
        .target(name: "VouchaTestSupport"),
        .testTarget(name: "VouchaTestSupportTests", dependencies: ["VouchaTestSupport"])
    ]
)
