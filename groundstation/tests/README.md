# Ground-station verification

From `groundstation/`, run `dotnet test Bajols.GroundStation.slnx --configuration Release`.

- **Bajols.Protocol.Tests** links the 63 shared JSON vectors and verifies wire bytes,
  typed fields, malformed frames, directions, unknown values and bounded stream recovery.
- **Bajols.Integration.Tests** uses deterministic onboard times for the transition
  scenarios, plus end-to-end encoded simulated sessions, wrong identity, command loss,
  stale status, input expiry, YAML validation, and serial bounds/cancellation. Its Linux
  pseudo-terminal test transfers actual driver bytes in both directions; it is skipped
  on Windows, where a hardware loopback test remains required.
- **Bajols.Desktop.Tests** loads the actual XAML headlessly, confirms initial unknown
  state, connects the simulator, qualifies/arms, observes telemetry, releases input,
  clears the presentation on disconnect and verifies emergency state survives reconnect.
  It also checks runtime YAML loading, validation failures preserving the active
  configuration, and the load button's availability before and after connection.
  Dashboard coverage includes theme switching and restoration, the live 16-point
  heading labels, signed pitch and roll limits, heading and yaw wrap boundaries,
  neutral-check progress binding,
  depth marker/limit colour and invalid-depth handling, simulated object placement,
  expanded object projection, and visible control layout at default/minimum sizes.
  Integration tests exercise exact object expiry/fading, source snapshot replacement,
  bounded placement and world points moving relative to the vehicle under thrust.

To check camera framing, retries, resizing, recording failures, radio report
validation, dashboard labels and status expiry, run from `groundstation/`

```sh
dotnet test Bajols.GroundStation.slnx --configuration Release --filter 'FullyQualifiedName~Camera|FullyQualifiedName~Radio|FullyQualifiedName~DirectionalSignalLabels'
```

For a manual check, [record simulator photos](../../Documentation/DIVE_CAMERA.md#try-it-without-a-camera).
Checking [RX and TX](../../firmware/radio/README.md#signal-strength) on the
dashboard requires the shore and buoy bridges.

For changes to sensor calibration or diagnostics, run the focused tests from
`groundstation/` with

```sh
dotnet test tests/Bajols.Desktop.Tests --filter 'FullyQualifiedName~ImuCalibrationTests|FullyQualifiedName~DiagnosticsTests'
```

These tests do not validate ballast physics, durable emergency/identity storage,
physical control inputs or powered actuator behavior. See [protocol conformance](../../protocol/CONFORMANCE.md) and
[ground-station operation](../README.md) for scope and hardware prerequisites.
