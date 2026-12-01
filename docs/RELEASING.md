# Release and security setup

Until the owner approves the first stable version, use `0.MINOR.PATCH`: increment MINOR for new or incompatible functionality and PATCH for fixes. After approval, use Semantic Versioning: MAJOR for incompatible changes, MINOR for backwards-compatible features and PATCH for fixes. Prerelease tags such as `v0.2.0-rc.1` are supported and marked prerelease.

Push a tag such as `v0.1.0` only when the commit is ready for distribution. The release workflow restores, builds and tests the tagged commit, scans dependencies with Snyk, and publishes a self-contained Windows x64 zip with a SHA-256 checksum. It rejects major versions above zero until the release policy is intentionally changed after owner approval. There is no release until a tag is pushed.

Add a GitHub Actions repository secret named `SNYK_TOKEN` from your Snyk account. Snyk checks on trusted pushes and releases fail if the token is missing; fork pull requests cannot access secrets and skip the Snyk job. CI still builds and tests those pull requests. Review changes from forks before running privileged workflows. Dependabot proposes updates weekly. Snyk scans restored NuGet assets; see [Snyk's .NET documentation](https://docs.snyk.io/supported-languages/supported-languages-list/.net/snyk-cli-for-.net).

The release zip is unsigned and contains an early application, not a tested window manager. A successful build does not validate Windows window behavior.
