# BAJOLS developer guide

Start with the [simulator](../groundstation/README.md#operate-the-simulator)
to observe a session without a board. Use the [build guide](../firmware/BUILD_AND_PROVISION.md)
to select firmware before connecting hardware.

## Trace a command

1. [MainWindowViewModel](../groundstation/Bajols.GroundStation/ViewModels/MainWindowViewModel.cs)
   presents operator actions and the latest confirmed state.
   [VehicleClient](../groundstation/Bajols.Communication/VehicleClient.cs)
   manages the session over a simulator or serial transport.
2. The [C# codec](../groundstation/Bajols.Protocol/README.md) and
   [C++ codec](../firmware/Libraries/BajolsProtocol/README.md) share the
   [BCP contract](../protocol/BCP_V1_DRAFT.md) and [wire vectors](../protocol/test-vectors/wire-v1.json).
   A decoded command still needs onboard authorization.
3. [BajolsSession](../firmware/Libraries/BajolsProtocol/src/BajolsSession.cpp)
   checks session state and command eligibility. The
   [journal](../protocol/FIRMWARE_STORAGE_PROPOSAL.md) stores identity,
   boot count and emergency state. See [offline tools](../firmware/tools/README.md)
   for provisioning.
4. [Vehicle startup and scheduling](../firmware/vehicle/src/bcpVehicle.cpp)
   select peripherals at compile time. The [bench adapter](../firmware/vehicle/src/actuators/benchVehicle.cpp)
   connects BCP to the [Mega outputs](Wiring/MEGA_ACTUATORS.md).

## Trace a reading

See [Add a telemetry sensor](ADDING_SENSORS.md) for a worked water temperature
example covering the Mega, record limits, simulator and dashboard.

Start with the [sensor map and slot assignments](Sensor_notes/README.md#mega-bench-telemetry-slots).
In the vehicle sketch,
`Acquire` builds a fresh snapshot every 200 ms. Follow the measurement ID,
quality flags and sample age to the desktop. A new packet can carry an old sample.

The [depth-controlled profile](DEPTH_BUOYANCY.md) also feeds calibrated depth
directly to the session interlocks and ballast controller on each vehicle pass.

Forward sonar follows a separate path through [FrontSonar](../firmware/vehicle/src/telemetry/frontSonar.cpp),
[object reports](../protocol/BCP_OBJECT_REPORTING_PROPOSAL.md) and
[ObjectReportCache](../groundstation/Bajols.Communication/ObjectReportCache.cs).
Check the source and scan sequence when diagnosing a disappearing marker.

## Trace a photo or a radio reading

- **Photos** travel in the vehicle session. When the Mega advertises camera
  support, the station requests JPEG fragments even with the preview closed.
  For Adafruit #397, [serialCamera.cpp](../firmware/vehicle/src/telemetry/serialCamera.cpp)
  opens Serial2 and [vc0706.h](../firmware/vehicle/src/telemetry/vc0706.h)
  advances the capture one command at a time. For ArduCAM,
  [benchCamera.cpp](../firmware/vehicle/src/telemetry/benchCamera.cpp) reads the FIFO.
  Both feed [DiveCamera.cs](../groundstation/Bajols.Communication/DiveCamera.cs)
  for retries, assembly and saving. Try the [simulator test card](DIVE_CAMERA.md#try-it-without-a-camera)
  to check recording without a board.
- **RF readings** originate at the [radio bridges](../firmware/radio/README.md#signal-strength).
  The shore bridge inserts a [local report](../protocol/BCP_V1_DRAFT.md#18-shore-radio-diagnostics)
  on USB. If RX and TX update while vehicle status is stale, check the
  buoy-to-Mega tether and the vehicle session separately.

## Verify a change

From the repository root with the native toolchain and .NET 10 SDK installed, run

```sh
python3 firmware/tests/bcp/run_native_tests.py
dotnet test groundstation/Bajols.GroundStation.slnx
```

Use the [conformance plan](../protocol/CONFORMANCE.md) and
[desktop test guide](../groundstation/tests/README.md) to choose additional
checks. Compile each affected [board profile](../firmware/BUILD_AND_PROVISION.md).
Host tests cannot verify physical wiring, actuator response or calibration.

## Bench references

- [Frame and print files](../hardware/electronics-frame/README.md) and [component references](../datasheets/README.md)
- [Two-Mega serial bridge](../firmware/tests/sketches/BcpSerialBridge/README.md) and [standalone controller](../firmware/tests/sketches/BcpRandomDive/README.md)
- [RF bridge builds](../firmware/radio/README.md) and [RS-422 tether wiring](Wiring/RF_BUOY_TETHER.md)
- [GitHub workflows](../.github/workflows) and [GitLab runners and releases](../.gitlab/README.md)
