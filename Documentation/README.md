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

## Tune depth-based ballast trim

Start with the [trim build, surface zero and hardware checks](DEPTH_BUOYANCY.md).
Use the opt-in `BAJOLS_DEPTH_BUOYANCY` profile. The standard dry bench build
drives the pump directly. **The tuning values below are experimental.**

[BallastTrim::Step](../firmware/vehicle/src/actuators/ballastTrim.h) tries to
establish a passive tendency to rise, sink or stay level. A correction changes
the amount of water in the tank even after the pump stops. The controller
therefore pulses, waits and measures again. There are no PID gains or target
depth to set. A neutrally trimmed boat can settle at a different depth after
each trial.

### Read a decision from the depth trace

Depth increases downward. The controller groups distinct samples by acquisition
time, computes an integer mean for each window, and subtracts the **previous**
mean from the **current** mean. Compare that difference in **millimetres**.
Sample spacing affects the time between means.

For example, start a neutral request at 0 ms with zero thrust and centered
planes. Assume fresh measurements every 100 ms, starting at 1,000 mm and
increasing by 3 mm per sample. After the two-second settling delay, the
controller sees the following synthetic trace.

| Sample times | Mean depth | Change | Decision |
| --- | ---: | ---: | --- |
| 2,000–3,000 ms | 1,075 mm | — | Establish baseline |
| 3,100–4,100 ms | 1,108 mm | +33 mm | First sinking observation, hold |
| 4,200–5,200 ms | 1,141 mm | +33 mm | Confirm sinking, request pump-out |

At 5,200 ms the same trace would satisfy a **Negative** request without a
pulse. For **Neutral**, the pump-out request ends on the first loop pass at
or after 5,320 ms unless interrupted. The next decision needs a fresh settling
period and three new windows. **Running** covers all of these stages. The
dashboard alone cannot tell you how long the motor ran.

### Tune one variable at a time

The settings live in [ballastTrim.h](../firmware/vehicle/src/actuators/ballastTrim.h).
Edit the source, rebuild and repeat the same trial. Keep a baseline build
for comparison. Start with actuator power disconnected for sensor and
output checks. Use independent recovery for supervised tank trials.

| Setting in the code | Initial value | Measurement to use |
| --- | --- | --- |
| Window in `at - window_` | 1,000 ms | Compare adjacent means at a fixed submerged depth to measure noise. Longer windows smooth short disturbances but delay every decision. |
| `candidate` comparisons | Neutral through ±12 mm, directional from ±25 mm | Compare stationary noise with the smallest repeatable free drift. Keep a gap between the two bands. Changes of 13–24 mm in magnitude remain unknown. Recheck both bands after changing the window. |
| `kSettleMs` | 2,000 ms | Time residual motion after forward and reverse thrust, plane input and pump braking. Allow the slowest transient to decay before collecting samples. |
| `kPulseMs` | 120 ms | Measure actual pump-on time and volume moved in each direction separately. Use the smallest repeatable correction that changes drift without repeatedly reversing it. The same duration applies in both directions. |
| `kMaxPulses` | 8 | Check cumulative displacement against usable tank travel in both directions. Treat this as a limit. A ninth requested correction reports **Failed**. Investigate the cause before rearming. |

For a dynamic diver, compare a trial from rest with one after coasting.
Keep the target unchanged and continue sending fresh commands. Any nonzero
forward, reverse or dive-plane effort interrupts a normal pulse and discards
the observation history. Settling begins once those inputs return to zero.
There is no speed sensor. If only the coasting trial shows a false correction,
check settling time before changing pulse size.

### Diagnose a trial

| Symptom | Check first |
| --- | --- |
| **Unavailable** with a working depth gauge | Check commanded effort, fill restrictions and surface contact. At less than 100 mm depth only negative seeking can adjust ballast. |
| **Running** with no pulse | Look for repeated target changes, sample gaps, or adjacent changes in the unknown band. Two consecutive classifications must agree. |
| Neutral alternates fill and empty | Check for residual motion after braking. If fully settled, measure whether one pulse carries drift past the opposite threshold. |
| **Completed** but the boat is pinned or tethered | Repeat free of contact in still water. Pressure alone cannot distinguish a restraint from neutral buoyancy. |
| **Failed** or repeated pulses with little effect | Stop and check pump direction, flow, tank travel, leaks and static ballast before changing the pulse budget. |

Keep depth protection separate from response tuning. The 400 ms freshness
limit, 4.5 m intervention and 4 m release threshold are part of the
[session interlocks](../firmware/Libraries/BajolsProtocol/src/BajolsMonitor.cpp).
Review [fault and emergency behavior](DEPTH_BUOYANCY.md#what-the-controller-does)
before changing any of them. Normal pulse limits do not govern evacuation.

### Record and verify a change

For each run, record the commit, build flags, payload, battery voltage,
starting ballast, target and preceding maneuver. Record timestamped depth,
sample age, mean changes, actual pump direction and duration, pulse count
and final observed drift. Use the acquisition time (`now - sample_age_ms`)
when replaying data. Telemetry is sampled every 200 ms and
can miss a complete pulse.

1. Reproduce the symptom in [ballast_tests.cpp](../firmware/tests/bcp/ballast_tests.cpp).
   `Trial::Run` takes millimetres per 100 ms sample. `TestPlant` assumes a
   fixed response to the first pulse. Changing `kPulseMs` alone will not
   change that model's displacement. Use measured responses for tuning tests.
2. Run `python3 firmware/tests/bcp/run_native_tests.py` and
   [compile the trim build](DEPTH_BUOYANCY.md#build-separately-from-the-dry-bench).
   Revisit timing assertions when changing windows or delays. Preserve checks
   for stale data, thrust interruption, target changes and budget exhaustion.
3. Compare all three targets from rest and after coasting. Check neutral from
   both rising and sinking starts. Record any disagreement between the estimate
   and observed motion. The desktop simulator does not run this firmware loop.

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
