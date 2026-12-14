# GitLab CI

Use an untagged Linux x86-64 Docker runner with outbound access for toolchain
downloads. Pushes and merge requests select checks by changed paths. Run a
pipeline manually to check all targets.

To include Windows tests and installers, register a PowerShell runner tagged
`windows` with the .NET 10 SDK and Inno Setup 6 in its default location.
Set the project CI/CD variable `ENABLE_WINDOWS` to `true` once it is available.

For weekly Arduino lint and Mega builds, create a pipeline schedule on the
default branch with cron `0 8 * * 2` and timezone UTC. Sketch artifacts contain
compiler logs and size summaries. The GitHub Action's size deltas are unavailable.

Push a new tag such as `v1.2.3` or `v1.2.3-rc.1` to build installers and firmware.
Download desktop packages from the package jobs. The firmware ZIP uses the
Generic Package Registry and a GitLab Release link. Enable the registry and
ensure the tag creator can publish packages and releases. The release job
expects a new release and fails if a release already exists for the tag.
