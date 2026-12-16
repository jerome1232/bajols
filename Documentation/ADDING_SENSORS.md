# Add a telemetry sensor

Use this guide for a scalar reading such as water temperature. For a sonar
scan with several contacts, follow the [object report path](README.md#trace-a-reading).
For JPEGs, use a [camera source](DIVE_CAMERA.md).

The worked example adds an **optional water temperature reading** to a Mega
bench build. It uses a hypothetical linear analog probe on A2. The pin,
calibration and build flag below are examples. The checked-in firmware
does not enable or implement this probe.

The [selected pressure sensor](Sensor_notes/README.md#depth-and-pressure)
also measures temperature for pressure compensation. If testing confirms
it tracks the water, reuse that compensated temperature in place of the
analog conversion below. The record budget and dashboard steps still apply.

## Plan the measurement

1. Specify what the instrument measures, where it is mounted and its unit.
   A probe in the water and a thermometer inside the electronics enclosure
   measure different things. Reserve `WaterTemperature` for the water.
2. Look up the [BCP telemetry table](../protocol/BCP_V1_DRAFT.md#84-telemetry).
   For water temperature both codecs already define ID `0x08`, signed
   millidegrees Celsius. The capability bit is `1 << (8 - 1)`, or `0x80`.
   A bus address, a record index and a measurement ID are independent.
3. Check the [sensor map](Sensor_notes/README.md) and [wiring](Wiring/MEGA_ACTUATORS.md).
   Confirm the supply, signal levels, pin or bus address, calibration and
   behavior on disconnect. Check local build flags for pin conflicts.
4. Budget records, sampling time and memory for the fullest enabled profile.
   Decide how old a sample can be before it becomes unusable. Keep monitoring
   separate from any decision to use a reading for control.

If the quantity has no ID, define its meaning, sign, scale and range in BCP
first. Update [C++](../firmware/Libraries/BajolsProtocol/src/BajolsProtocol.h)
and [C#](../groundstation/Bajols.Protocol/ProtocolTypes.cs) IDs, supported
masks, codec validation and [shared wire vectors](../protocol/test-vectors/wire-v1.json).
Check how older peers handle the new ID before advertising it. Two probes
with the same ID cannot appear in one snapshot.

## Count the records before adding one

[Acquire](../firmware/vehicle/src/bcpVehicle.cpp) builds a snapshot every
200 ms. The [shared Mega bench profile](../firmware/mega-bench.flags) can
fill the entire packet.

| Source | Records | Maximum count |
| --- | --- | ---: |
| Fixed slots 0–3 | Depth, supply voltage, heading, pitch | 4 |
| MPU | Relative yaw, roll | 2 |
| INA228 | Current, charge used, energy used | 3 |
| Bench | Estimated RPM, diagnostics | 2 |
| Total | | 11 |

The INA228 also updates the existing voltage slot. The IMU updates heading
and pitch in place. Keep those four fixed slots stable, even when unavailable.
An 11-record payload uses 89 bytes. A twelfth would need 97 bytes, over the
96-byte limit. Writing `records[11]` already overruns the array before
[SetTelemetry](../firmware/Libraries/BajolsProtocol/src/BajolsMonitor.cpp)
can reject the packet.

This example trades the RPM estimate for temperature only in the opt-in
build. Diagnostics stay available. To keep both readings, design and test
a schedule that alternates optional records across snapshots, including
freshness and dropped-packet behavior, or choose a profile with spare capacity.

## Work through water temperature

### 1. Convert a probe reading

Assume a linear probe with measured calibration points of 100 ADC counts
at −5 °C and 900 counts at 35 °C. The slope is 40,000 m°C / 800 counts,
or 50 m°C per count. Use your probe’s actual conversion curve and ADC
reference before connecting hardware. A nonlinear thermistor needs its own
conversion. These example bounds deliberately reject extrapolation.

In [telemetrySensors.cpp](../firmware/vehicle/src/telemetry/telemetrySensors.cpp),
insert this helper just before the anonymous namespace closes above
`BatteryDiagnostics`. It reuses the file’s quality constants.

```cpp
#if defined(BAJOLS_WATER_TEMP_ADC_PIN)
#if !defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL) || !defined(__AVR_ATmega2560__)
#error "This example requires the Mega 2560 bench profile."
#endif
bcp::TelemetryRecord ReadWaterTemperature() {
  const int counts = analogRead(BAJOLS_WATER_TEMP_ADC_PIN);
  const auto id = bcp::MeasurementId::kWaterTemperature;
  if (counts < 100 || counts > 900) {
    return {id, kSensorFault, bcp::kUnknownAgeMs, 0};
  }
  const int32_t milliC = (counts - 100L) * 50L - 5000L;
  return {id, kValid, 0, milliC};
}
#endif
```

The `L` suffix keeps intermediate arithmetic wide enough on AVR. Age zero
means the ADC was sampled during this acquisition. A disconnected analog
input can float inside the accepted range. Verify open-circuit detection
with the chosen hardware before trusting this check.

### 2. Publish a record and advertise it

At the end of `ReadTelemetrySensors` in the same file, before
`(void)telemetry;`, append the new record. The RPM change below reserves
its slot. Apply both changes together.

```cpp
#if defined(BAJOLS_WATER_TEMP_ADC_PIN)
  telemetry.records[telemetry.count++] = ReadWaterTemperature();
#endif
```

In [bcpVehicle.cpp](../firmware/vehicle/src/bcpVehicle.cpp), replace the
bench branch’s `kBenchTelemetryMask` definition with the following.
Keep the outer bench guard and its zero-mask alternative.

```cpp
constexpr uint32_t kBenchTelemetryMask =
#if defined(BAJOLS_WATER_TEMP_ADC_PIN)
    bcp::MeasurementBit(MeasurementId::kWaterTemperature) |
#else
    bcp::MeasurementBit(MeasurementId::kPropulsionRpm) |
#endif
    bcp::MeasurementBit(MeasurementId::kBenchDiagnostics);
```

In `Acquire`, wrap the block from `auto& rpm =` through the closing brace
of `if (bench_hardware.RpmEstimateAvailable())` in
`#if !defined(BAJOLS_WATER_TEMP_ADC_PIN)` and `#endif`. End the guard
**before** `uint32_t flags;` so diagnostics still run.

The capability describes what the build can report. Keep it set during
sensor faults. An unadvertised ID causes `SetTelemetry` to reject the
whole snapshot, which can make unrelated readings go stale.

### 3. Compile a local variant

After applying the example, run from the repository root with the
[AVR toolchain](../firmware/BUILD_AND_PROVISION.md#toolchains). This
compiles the actuator-enabled USB bench profile without uploading it.

```sh
arduino-cli compile --fqbn arduino:avr:mega \
  --libraries firmware/Libraries \
  --build-property "compiler.cpp.extra_flags=$(cat firmware/mega-bench.flags) -DBAJOLS_WATER_TEMP_ADC_PIN=A2" \
  firmware/vehicle
```

Repeat without the added flag to check the original RPM build. For a real
installation, document the probe, wiring, calibration and build option in
the [sensor map](Sensor_notes/README.md) and [vehicle guide](../firmware/vehicle/README.md).

### 4. Show the value on the dashboard

In [MainWindowViewModel.cs](../groundstation/Bajols.GroundStation/ViewModels/MainWindowViewModel.cs),
add a property beside `Voltage`. The existing formatter divides by the scale,
checks quality and freshness, and adds the simulated or estimated suffix.

```csharp
/// <summary>Water temperature from the external probe.</summary>
public string WaterTemperature => Measurement(MeasurementId.WaterTemperature, 1000, "°C");
```

In [SubmarineAttitude.axaml](../groundstation/Bajols.GroundStation/Views/SubmarineAttitude.axaml),
add a labeled reading in the stack containing `BatteryUsage`. Check the
layout at the smallest supported window size.

```xml
<TextBlock Text="Water temperature" FontSize="12" />
<TextBlock Text="{Binding WaterTemperature}" FontSize="12" />
```

To exercise the UI first, in [SimulatedVehicle.cs](../groundstation/Bajols.Simulator/SimulatedVehicle.cs)
change the measurement mask in `GetCapabilities()` from `0x7d` to `0xfd`
and add this entry to the telemetry record array alongside depth.
The existing `quality` includes both Valid and Simulated.

```csharp
new(MeasurementId.WaterTemperature, quality, 0, 18250),
```

Reconnect the [simulator](../groundstation/README.md#operate-the-simulator)
to refresh capabilities. Expect **18.25 °C SIM**. No camera, tether or
radio driver changes are needed for this existing measurement ID.

## Adapt the example to a slower digital probe

Initialize the device in `BeginTelemetrySensors`. For I²C, check the
`Wire.h` and bus initialization guards in `telemetrySensors.cpp` with the
new sensor as the only enabled device. The bench PWM shield already starts
the shared bus. Bound bus timeouts and handle missing devices.

For a conversion that takes several loops, follow the scheduling pattern
of `StepImuAttitude(now)` in `bcpVehicle.cpp`. Start the conversion, return
to the loop, then poll for completion or timeout on subsequent passes.
Avoid waiting in `Acquire`. Cache the last successful sample with its
timestamp. Pass `now` into the reader and use unsigned elapsed time,
saturating known age at 65,534 ms. Reserve 65,535 for unknown age.
The runtime adds time since snapshot acquisition. Reusing a cached value
with age zero would make a stalled probe look fresh. Report faults explicitly
and test recovery on the next successful conversion.

## Verify the change

| Input or condition | Expected result |
| --- | --- |
| ADC 100, 175, 200, 900 | −5000, −1250, 0, 35000 m°C respectively, all valid |
| ADC 99 or 901 | SensorFault, unknown age, dashboard shows `— °C` |
| Shared vector `telemetry_depth_temperature` | ID 8, −1250 m°C, age 40 ms, valid and estimated |
| Full bench with diagnostics available | 11 distinct IDs, water temperature present, RPM absent |
| Original bench without the new flag | RPM retained, temperature absent |
| Stale sample or lost session | No current temperature displayed |
| Successful reading after a fault | New value and age replace the fault |

Add conversion tests using fixed counts, a snapshot test that checks the
mask and maximum count, and desktop tests for stale, simulated and invalid
readings. Run the [native and desktop suites](README.md#verify-a-change).
The existing wire vector covers encoding, not probe conversion. On the
bench, disconnect actuator power, compare against a reference thermometer
at several points and check telemetry timing during faults and recovery.
