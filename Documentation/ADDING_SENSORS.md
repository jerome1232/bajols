# Add a telemetry sensor

Use this guide for a scalar reading such as water temperature. For a sonar
scan with several contacts, follow the [object report path](README.md#trace-a-reading).
For JPEGs, use a [camera source](DIVE_CAMERA.md).

The worked example follows the [MS5837-30BA](Sensor_notes/README.md#depth-and-pressure)
from its I²C conversion to the dashboard. Water temperature is enabled in
the shared Mega bench profile. Depth from this module is still pending.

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
| INA228 | Current, charge used | 2 |
| MS5837-30BA | Water temperature | 1 |
| Bench | Estimated RPM, diagnostics | 2 |
| Total | | 11 |

The INA228 also updates the existing voltage slot. The IMU updates heading
and pitch in place. Keep those four fixed slots stable, even when unavailable.
An 11-record payload uses 89 bytes. A twelfth would need 97 bytes, over the
96-byte limit. Writing `records[11]` already overruns the array before
[SetTelemetry](../firmware/Libraries/BajolsProtocol/src/BajolsMonitor.cpp)
can reject the packet.

The shared profile retains RPM and diagnostics. Water temperature now
occupies slot 8, previously used for battery energy. The firmware still
sends charge in mAh. BCP retains energy ID `0x0B` for other implementations.
The compiler checks the number of advertised IDs against the record limit.
To add another measurement, first free a slot or design and test a schedule
that rotates optional records across snapshots.

## Work through water temperature

### 1. Acquire without waiting

[Ms5837Temperature](../firmware/vehicle/src/telemetry/ms5837.h) takes a bus
reference so the same driver works with Arduino Wire and a test double.
Trace `Step(now)` through these stages.

1. Send reset to seven-bit address `0x76`, then allow at least 4 ms before
   reading the seven PROM words. Verify CRC-4 and the temperature coefficients.
2. Start a D2 conversion with `0x5A`. Return to the vehicle scheduler while
   it runs. After at least 20 ms, read the three ADC bytes.
3. Apply first and second order compensation from the
   [30BA datasheet](https://discuss.bluerobotics.com/uploads/short-url/m8bADFTsQQTkJml6GdMJyKCBkT7.pdf).
   Use 64-bit intermediates for the squared temperature difference. Convert
   hundredths of a degree to millidegrees by multiplying by ten.
4. Save the conversion start time as a conservative timestamp. A failed
   transfer or invalid reading invalidates the sample and starts a one-second
   retry interval. The driver rejects samples aged 400 ms or more.

### 2. Advertise the reading and add it to the snapshot

In [bcpVehicle.cpp](../firmware/vehicle/src/bcpVehicle.cpp), the same
`BAJOLS_MS5837_30BA` guard controls the driver, capability and record.
The three integration points are shown separately below.

```cpp
// Include this bit in kTelemetryMask when the driver is enabled.
constexpr uint32_t kTemperatureMask = bcp::MeasurementBit(MeasurementId::kWaterTemperature);

// In Step, advance the driver on every pass before the 200 ms sample check.
water_temperature.Step(now);

// In Acquire, after the battery records and before bench RPM.
telemetry.records[telemetry.count++] = water_temperature.Sample(now);
```

A missing configured sensor keeps its capability and reports SensorFault
with unknown age. An unadvertised record causes `SetTelemetry` to reject
the whole snapshot. A second probe for the same quantity should replace
the source of this record, never append a duplicate ID.

### 3. Compile the shared profile

Run from the repository root with the
[AVR toolchain](../firmware/BUILD_AND_PROVISION.md#toolchains).
This compiles the actuator-enabled USB bench profile without uploading.

```sh
arduino-cli compile --fqbn arduino:avr:mega \
  --libraries firmware/Libraries \
  --build-property "compiler.cpp.extra_flags=$(cat firmware/mega-bench.flags)" \
  firmware/vehicle
```

For a build without this sensor, remove `-DBAJOLS_MS5837_30BA` from a
local copy of the flags. The mask and record should disappear together.

### 4. Display and simulate the value

[MainWindowViewModel.cs](../groundstation/Bajols.GroundStation/ViewModels/MainWindowViewModel.cs)
uses the existing formatter for scale, quality, freshness and provenance.

```csharp
public string WaterTemperature => Measurement(MeasurementId.WaterTemperature, 1000, "°C");
```

[SubmarineAttitude.axaml](../groundstation/Bajols.GroundStation/Views/SubmarineAttitude.axaml)
binds the value beside RPM. [SimulatedVehicle.cs](../groundstation/Bajols.Simulator/SimulatedVehicle.cs)
includes bit `0x80` in the simulator mask `0xfd` and emits the following
record with Valid and Simulated set.

```csharp
new(MeasurementId.WaterTemperature, quality, 0, 18250),
```

Connect the [simulator](../groundstation/README.md#operate-the-simulator)
and expect **Water 18.25 °C SIM**. No bridge changes are required.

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
| Simulated bus, D2 equals 256 × C5 | 20000 m°C, valid |
| Bad calibration CRC or disconnected module | SensorFault, unknown age, dashboard shows `— °C` |
| Shared vector `telemetry_depth_temperature` | ID 8, −1250 m°C, age 40 ms, valid and estimated |
| Full bench with diagnostics available | 11 distinct IDs, temperature and RPM present, energy absent |
| Same profile without the temperature flag | 10 records, temperature capability absent |
| Stale sample or lost session | No current temperature displayed |
| Successful reading after a fault | New value and age replace the fault |

See the [driver tests](../firmware/tests/bcp/ms5837_tests.cpp) for examples
of calibration, compensation and recovery checks. Run the
[native and desktop suites](README.md#verify-a-change). On the bench,
disconnect actuator power, compare against a reference thermometer at
several points and check telemetry timing during faults and recovery.
