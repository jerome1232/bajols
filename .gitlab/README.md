# GitLab CI

Use an untagged Linux x86-64 Docker runner with outbound access for toolchain
downloads. Pushes and merge requests select checks by changed paths. Run a
pipeline manually to check all targets.

Branch pushes, merge requests and manual branch pipelines produce desktop
downloads under **Build → Artifacts**. The Linux runner builds all four files.

| Job | Downloads |
| --- | --- |
| `package-linux: [linux-x64]` | AMD64 DEB and x86-64 RPM |
| `package-linux: [linux-arm64]` | ARM64 DEB |
| `package-portable` | Self-contained Windows x64 EXE |

Branch and merge request builds use `0.0.0-ci.<pipeline IID>` (Linux uses
`0.0.0~ci.<pipeline IID>`). Only pushed version tags publish releases.

For Windows tests and an additional Inno Setup installer artifact on tags,
register a PowerShell runner tagged
`windows` with the .NET 10 SDK and Inno Setup 6 in its default location.
Set the project CI/CD variable `ENABLE_WINDOWS` to `true` once it is available.

For weekly Arduino lint and Mega builds, create a pipeline schedule on the
default branch with cron `0 8 * * 2` and timezone UTC. Sketch artifacts contain
compiler logs and size summaries. The GitHub Action's size deltas are unavailable.

The [check jobs](ci/checks.yml) and [publish jobs](ci/publish.yml) both read
[mega-bench.flags](../firmware/mega-bench.flags) for the USB Mega profile.
The tagged Serial1 image is a monitor. See [firmware artifacts](../firmware/BUILD_AND_PROVISION.md#upload-firmware-from-a-tagged-build)
for the matching sketch and board. Neither job provisions a vehicle identity.

Push a new tag such as `v1.2.3` or `v1.2.3-rc.1` to publish all four
desktop files and the firmware ZIP to the Generic Package Registry with
download links on the GitLab Release. Enable the registry and
ensure the tag creator can publish packages and releases. The release job
expects a new release and fails if a release already exists for the tag.
