# Changelog

## [1.1.0] - 2026-12-01

### Added
- Windows installer. NNote installs for the current user by default (no admin rights needed), adds a Start menu shortcut and an optional desktop shortcut, and can be removed from *Settings → Apps*.

### Changed
- NNote now ships self-contained: you no longer need to install a .NET runtime to use it.
- Updated from .NET 6, which is out of support, to .NET 10 (LTS).
- The app icon is now part of the repository, so a fresh clone builds without extra steps.
