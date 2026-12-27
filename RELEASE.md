# Servo Release Process

## Versioning

Servo follows [Semantic Versioning](https://semver.org/). The C embedding API
(`ffi/capi`) is versioned separately from the engine crate versions.

- **Major**: Breaking changes to the public API (C ABI, Rust APIs, FFI signatures)
- **Minor**: New features, backward-compatible additions
- **Patch**: Bug fixes, security patches, no API changes

## Release Cadence

- **Patch releases**: As needed for security fixes and critical bug fixes
- **Minor releases**: Every 6-8 weeks, containing accumulated features
- **Major releases**: When breaking API changes are justified

## Release Steps

1. Create a release branch from `main`: `release/vX.Y.Z`
2. Update `Cargo.toml` workspace version and `ffi/capi/Cargo.toml` version
3. Update `ABI_STABILITY.md` with the new ABI version
4. Generate changelog: `git-cliff --config cliff.toml --output CHANGELOG.md`
5. Review changelog for accuracy
6. Create a git tag: `vX.Y.Z`
7. Create a GitHub release from the tag with the changelog notes
8. Publish crates.io release (if applicable): `cargo publish --dry-run` then `cargo publish`

## Security Releases

Security vulnerabilities are patched immediately and released as out-of-band
patch releases. See `SECURITY.md` for disclosure process.

## Breaking Change Policy

Breaking changes to the C embedding API require:
- Update to `ABI_STABILITY.md`
- Deprecation period (at least one minor release)
- Migration guide in `docs/embedding/`
