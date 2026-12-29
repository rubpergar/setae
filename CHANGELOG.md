# Changelog

All notable changes to Setae will be documented here.

The project is in active MVP validation.

## [0.1.2] - 2026-09-20

### Changed

- Simplified end-user release notes with direct download and launch instructions.
- Updated GitHub Actions to current Node.js 24-compatible action versions.
- Made the release restore explicitly target `win-x64` before publishing.

### Fixed

- Release publishing no longer fails because the runtime-specific assets file is missing.

There are no runtime application behavior changes in this release.

## [0.1.1] - 2026-09-20

### Added

- First public portable Windows release.
- SHA-256 verification file and third-party license notices.

## Unreleased

### Added

- Application icon and in-app logo mark based on the updated Setae logo.

### Changed

- Adopted a minimal Whisper Capsule layout for the main window and refreshed the interface with the verified palette, accessible focus states, reduced-motion support, and smoother panel and notice transitions.
- Refactored preference validation, monitoring, audio lifecycle, and settings persistence, and expanded automated tests.

### In progress

- Validation with integrated, USB, Bluetooth, and headset microphones.
- Long-session stability and resource measurements.
- Authenticode signing and a system-tray background mode remain future work.
