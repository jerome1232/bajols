# Firmware builds and persistent identity provisioning

This guide covers the standard BCP firmware on **Arduino Mega 2560** and
**classic ESP32 Dev Module with 4 MB flash**. The wire protocol and 192-byte journal
record format are the same. The storage adapters and programming commands differ.
Other ESP32 boards need their own FQBN, flash-size/partition and USB settings checked;
the BCP actuator bench build is Mega-only.

All commands below are manual examples, run from the repository root in Bash.
Replace serial ports with your actual board. Close the ground station and Serial
Monitor before service operations. Compile CI and offline tests never upload,
provision, erase a board or change ground-station configuration.

## Firmware layout

| Directory | Contents |
| --- | --- |
| [`firmware/vehicle`](vehicle/README.md) | Vehicle sketch and board profiles. `src/actuators` contains bench control, PWM and motor hardware. `src/telemetry` contains vehicle sensor drivers. |
| [`firmware/monitor`](monitor/monitor.ino) | Standalone BCP monitor for identity provisioning and actuator-free checks. |
| [`firmware/radio`](radio/README.md) | Mega and ESP32 BCP shore and buoy radio bridges. |
| [`firmware/Libraries/BajolsProtocol`](Libraries/BajolsProtocol/README.md) | Shared BCP codecs, runtime, transport interfaces and storage adapters. |
| [`firmware/tests/sketches`](tests/sketches) and [`firmware/tests/bcp`](tests/bcp) | Arduino check sketches and host-side protocol tests. |
| [`firmware/tools`](tools/README.md) | Host-side identity and storage provisioning tools. |

Keep each Arduino sketch's main `.ino` and any board-specific `partitions.csv`
in its sketch directory. Keep drivers used by one sketch under its `src/`
directory. Put code shared across sketches in `firmware/Libraries`.
Wiring diagrams live in [Documentation/Wiring](../Documentation/Wiring).

## Upload firmware from a tagged build

After a version tag is pushed, open the corresponding GitHub release and
download `bajols-firmware-<tag>.zip` from **Assets**. The ZIP contains a
separate directory for each profile under `firmware/`. Individual firmware
artifacts are also available from the tagged **Actions → Publish BAJOLS** run.

| Artifact prefix | FQBN | Sketch to pass to Arduino CLI |
| --- | --- | --- |
| `firmware-mega-bench` | `arduino:avr:mega` | `firmware/vehicle` |
| `firmware-mega-sub-tether-monitor` | `arduino:avr:mega` | `firmware/vehicle` |
| `firmware-mega-shore-radio` | `arduino:avr:mega` | `firmware/radio` |
| `firmware-mega-buoy-radio` | `arduino:avr:mega` | `firmware/radio` |
| `firmware-esp32-shore-radio` | `esp32:esp32:esp32` | `firmware/radio` |
| `firmware-esp32-buoy-radio` | `esp32:esp32:esp32` | `firmware/radio` |

The Mega bench image uses the [USB actuator bench profile](#mega-compile-and-upload-with-actuator-writes).
The sub image uses the [writable Serial1 tether monitoring profile](#mega-use-the-rf-buoy-and-rs-422-tether)
and requires a provisioned identity. In-water actuator control still requires
calibrated depth and ballast feedback.
See the [radio bridge wiring](radio/README.md) for the shore and buoy boards.

Check out the matching tag, install Arduino AVR Boards 1.8.8 or Arduino-ESP32
3.3.9 for your board, and extract the download into its own directory. From
the repository root, set `FQBN` and `SKETCH` using the table, `PORT` to the
board's USB serial port, and `UPLOAD_DIR` to the directory containing your
profile's upload files. In the release ZIP, the profile directory names omit
the `firmware-` artifact prefix. Upload
the precompiled files with Arduino CLI:

```sh
arduino-cli upload --fqbn "$FQBN" --port "$PORT" --input-dir "$UPLOAD_DIR" "$SKETCH"
```

## Bench build paths

1. [USB serial actuator bench build](#mega-compile-and-upload-with-actuator-writes)
   for a Mega 2560 connected directly to the ground station.
2. [RF bench setup](radio/README.md#build) for the two ESP32
   bridges, followed by the [Mega Serial1 tether build](#mega-use-the-rf-buoy-and-rs-422-tether)
   when testing a tethered vehicle.

### Optional Mega camera

The standard tagged builds omit the camera. Use the
[camera build helper](../Documentation/DIVE_CAMERA.md#build-the-camera-firmware)
to select one driver for the Mega bench profile.

| Camera | Helper option | Driver source |
| --- | --- | --- |
| Adafruit #397 on Serial2 | `--camera vc0706` | Built into the vehicle firmware |
| ArduCAM Mini 2MP Plus on SPI and I²C | `--camera arducam` (default) | Bundled ZIP |

Add `--serial1` for the tether. This changes the BCP connection and disables
USB calibration. The camera stays on its own pins. Use the helper’s output
directory when uploading so the standard build does not replace your selection.

## Storage and safety boundary

| Item | Mega 2560 | ESP32 Dev Module |
|---|---|---|
| Physical storage | 4096-byte hardware EEPROM | Dedicated 24 KB flash NVS partition |
| Adapter | `MegaEepromStorage` | `Esp32NvsStorage` with flash worker |
| Journal address | Explicit physical EEPROM base, usually 0 | Logical base **0**, never a flash address |
| Physical partition | Not applicable | `bajols`, offset `0x310000`, size `0x6000` |
| Durable representation | Six 32-byte records in EEPROM | Namespace `journal`, six 32-byte blobs `r0`…`r5` |
| Default build | No EEPROM writes; boot advance refused | No dedicated-NVS initialization or writes; startup refused |
| Writable opt-in | Same BCP build definitions shown below | Same definitions; timeout covers asynchronous record commit |
| Initial image | Sparse `identity.eep.hex` | `bajols-nvs.bin` from Espressif's NVS encoder |

A live BCP session needs provisioned identity **and** a writable build, because
verified startup durably advances the boot counter. Default read-only firmware
cannot complete the handshake. Blank/corrupt/missing records fail closed; there is
no automatic initial identity creation, erase, format-on-error or reset-to-zero.
A write-enabled build can restore a missing boot-counter commit marker when
both payloads match a valid committed record, then advance the counter normally.

Initial provisioning is only for a **new, never-used identity**. Both offline
tools refuse an occupied target and existing output directory. The ground station
offers [fresh Mega reprovisioning](../groundstation/README.md#provision-a-mega-2560)
when deliberately retiring an old identity. Preserve the bundle and unique ID in
your vehicle records. Use the existing identity when recovering a connection.

Initial emergency records are **latched**, so a newly provisioned board can
report an emergency stop on first connection. The standard runtime on both
platforms keeps Arm unavailable. On the Mega bench build, restore the D29 stop loop,
select PC ownership with D28, maintain at least 10.8 V for one second with the
default battery settings and use **Clear emergency latch** once evacuation
ends. Wait for the verified transition to **Disarmed** before qualifying neutral.

## Toolchains

The verified versions are Arduino CLI **1.6.0**, Arduino AVR core **1.8.8**,
Arduino-ESP32 **3.3.9**, and Espressif NVS generator package **0.3.0**.

```sh
arduino-cli core update-index --additional-urls https://espressif.github.io/arduino-esp32/package_esp32_index.json
arduino-cli core install arduino:avr@1.8.8
arduino-cli core install esp32:esp32@3.3.9 --additional-urls https://espressif.github.io/arduino-esp32/package_esp32_index.json
arduino-cli board list
```

ESP32 core installation includes compilers for several chips and needs several
GB of disk space. The default BCP sketch uses the local `BajolsProtocol` library
and board core.

In Arduino IDE, add the Espressif board-manager URL above, install the same board
core, and select Mega 2560 or ESP32 Dev Module. The latter requires 4 MB flash and
the supplied sketch `partitions.csv`; do not replace that layout with an unrelated
partition scheme. Use Arduino CLI for the explicit build definitions below so the
exact persistent-storage settings are reproducible. On Windows, serial ports look
like `COM3`, tool paths are under the Arduino15 directory in Local AppData, and
Python venv activation uses `Scripts` instead of `bin`.

## Compile without hardware writes

```sh
arduino-cli compile --fqbn arduino:avr:mega --libraries firmware/Libraries --output-dir /tmp/bajols-build/mega-readonly firmware/vehicle
arduino-cli compile --fqbn esp32:esp32:esp32 --libraries firmware/Libraries --output-dir /tmp/bajols-build/esp32-readonly firmware/vehicle
```

Both are actuator-disabled. `BAJOLS_BCP_DEMO_TELEMETRY` optionally generates clearly
simulated depth/supply/heading/pitch instead of unavailable sensor reports; it does
not enable control or bypass verified identity. A demo-only build is still read-only.
Add `-DBAJOLS_BCP_DEMO_DEPTH_MM=4500` alongside that flag to report a fixed
simulated depth of 4.5 m. The default demo depth is 2 m.

For ground-station actuator testing, use the opt-in
[Mega actuator bench build](#mega-compile-and-upload-with-actuator-writes).

### Monitoring-only target

`firmware/monitor` also builds for both boards and uses the same
provisioned records and partition map. To build it, substitute that sketch path
in the commands above. Its writable definitions use `BAJOLS_MONITOR_ENABLE_EEPROM_WRITES`,
`BAJOLS_MONITOR_EEPROM_BASE` and `BAJOLS_MONITOR_WRITE_TIMEOUT_MS`, with the same
board-specific base/timeout rules. It advertises no instrument types and has no
demo-telemetry option. Switching these two firmware targets does not justify
resetting or reprovisioning the existing board identity.

## Mega: initial provisioning

### 1. Load read-only firmware and obtain a stable backup

For a new board on the bench, manually upload the read-only build:

```sh
MEGA_PORT=/dev/ttyACM0
arduino-cli upload --fqbn arduino:avr:mega --port "$MEGA_PORT" --input-dir /tmp/bajols-build/mega-readonly firmware/vehicle
```

Do not use a running EEPROM-write-enabled application while preparing/verifying an
initial dump; resets can advance the journal. A read-only avrdude command does not
prevent the application itself from writing after avrdude releases the board.

#### Dump the Mega EEPROM using an Uno as ISP

Use a classic AVR Uno (such as an Uno R3) as the programmer. Some Mega 2560
serial bootloaders misaddress EEPROM, so a 4096-byte dump from `-c wiring` can
contain duplicated data. The standard AVRDUDE paged read through ArduinoISP
also produced a mirrored dump in bench testing. Use the direct-address reader
below for the backup and readback.
[Mega bootloader EEPROM issue](https://github.com/arduino/ArduinoCore-avr/pull/24)

1. Connect the Uno by USB. In Arduino IDE, select **Arduino Uno** and the Uno's
   port. Open **File > Examples > 11.ArduinoISP > ArduinoISP** and upload it
   using the normal **Upload** button.
2. Unplug both boards before wiring. Disconnect the Mega's USB cable and any
   other power source. For a bare Mega on the bench, the Uno supplies 5 V over
   the jumper below. Use the Mega's main ATmega2560 ICSP header near the center
   of the board. The second ICSP header near the USB connector is for the USB
   interface chip. [Arduino ISP wiring guide](https://support.arduino.cc/hc/en-us/articles/4841602539164-Burn-the-bootloader-on-UNO-Mega-and-classic-Nano-using-another-Arduino)

   | Uno R3 | Mega 2560 |
   | --- | --- |
   | D10 | RESET |
   | D11 | MOSI (D51) |
   | D12 | MISO (D50) |
   | D13 | SCK (D52) |
   | 5V | 5V |
   | GND | GND |

3. Reconnect only the Uno's USB cable. Use the Uno's serial port in the command
   below. If opening the port resets the Uno and the reader cannot sync, put a
   10 µF capacitor between **Uno RESET** and **Uno GND** (positive lead to RESET)
   after uploading ArduinoISP. Remove it before uploading another Uno sketch.

Install PySerial for the Python interpreter you use (for example,
`python3 -m pip install pyserial` in an active virtual environment). From the
repository root, run:

```sh
UNO_PORT=/dev/ttyUSB0  # Replace with the Uno's port
python3 firmware/tools/dump_mega_eeprom.py --port "$UNO_PORT" --output /tmp/mega-before.bin
```

The reader checks for ATmega2560 signature `0x1e9801` and saves all **4096 bytes**,
including trailing `0xFF` bytes. Choose a new output filename if one already
exists. The selected 192-byte window must be entirely erased.

### 2. Prepare and review the offline image

```sh
python3 firmware/tools/provision_identity.py prepare --initial-provision --input /tmp/mega-before.bin --base 0 --generate-id --output /tmp/mega-provision
```

Review `manifest.json` and `REVIEW.txt`, including vehicle ID, original dump hash
and physical EEPROM base. Use `--vehicle-id` instead of `--generate-id` only for an
explicitly assigned, unique new 32-hex-character ID. No device is accessed here.

### 3. Manually program only the selected EEPROM window

Keep the Uno-as-ISP wiring in place for programming and readback. This command
writes hardware. It is a separate service action after bundle review.
Do not add a chip erase, force signature override, or an EEPROM-wide erase.
The AVRDUDE path below is for the tested Linux installation. If AVRDUDE reports
a verification mismatch, take the direct-address readback before considering a
retry. The paged verification read can report a mismatch after a successful write.

```sh
AVRDUDE_DIR="$HOME/.arduino15/packages/arduino/tools/avrdude/8.0.0-arduino1"
"$AVRDUDE_DIR/bin/avrdude" -C "$AVRDUDE_DIR/etc/avrdude.conf" -p m2560 -c stk500v1 -P "$UNO_PORT" -b 19200 -D -A -U eeprom:w:/tmp/mega-provision/identity.eep.hex:i
python3 firmware/tools/dump_mega_eeprom.py --port "$UNO_PORT" --output /tmp/mega-after.bin
python3 firmware/tools/provision_identity.py verify --original /tmp/mega-before.bin --readback /tmp/mega-after.bin --manifest /tmp/mega-provision/manifest.json
```

Verification checks the exact initial records and compares every byte outside
the selected window against the original backup. Use the direct-address reader
for both files to establish that those bytes were preserved. Stop if verification
fails; do not repeatedly reprovision.

### 4. Compile and manually upload the writable runtime

Unplug the Uno and disconnect the jumper wires before reconnecting the Mega by
USB. Set `MEGA_PORT` to the Mega's current serial port.

The following 10 ms byte timeout is a development example requiring validation for
the actual board. The base must match the reviewed provisioned window.

```sh
arduino-cli compile --fqbn arduino:avr:mega --libraries firmware/Libraries --output-dir /tmp/bajols-build/mega-live --build-property 'compiler.cpp.extra_flags=-DBAJOLS_BCP_ENABLE_EEPROM_WRITES -DBAJOLS_BCP_EEPROM_BASE=0 -DBAJOLS_BCP_WRITE_TIMEOUT_MS=10' firmware/vehicle
arduino-cli upload --fqbn arduino:avr:mega --port "$MEGA_PORT" --input-dir /tmp/bajols-build/mega-live firmware/vehicle
```

Actual boot-counter/latch writes now occur. Do not run initial-image verification
after the runtime has advanced the counter; it is no longer the initial image.

### Mega: compile and upload with actuator writes

Use a provisioned Mega 2560 on a dry bench with the propeller removed. Complete
steps 1–3 above for a new board. Reuse the existing identity and EEPROM base
from the provisioning manifest for an already provisioned board. Set
`MEGA_PORT` to the Mega's USB serial port.

```sh
arduino-cli compile --fqbn arduino:avr:mega \
  --libraries firmware/Libraries \
  --output-dir /tmp/bajols-build/mega-bcp-bench \
  --build-property "compiler.cpp.extra_flags=$(cat firmware/mega-bench.flags)" \
  firmware/vehicle

arduino-cli upload --fqbn arduino:avr:mega --port "$MEGA_PORT" \
  --input-dir /tmp/bajols-build/mega-bcp-bench firmware/vehicle
```

GitHub and GitLab build the same [Mega bench profile](mega-bench.flags).
It enables MPU-9250/6500 attitude at `0x68` (AD0 low), AK8963 detection
and [USB calibration](vehicle/README.md#usb-sensor-calibration-on-the-mega-2560).
For custom builds, adjust a local copy of the flags file and use its path above.
Match the EEPROM base to the manifest. USB calibration reserves bytes
2048–4095, so the 192-byte identity journal must start at or below 1856.
If an existing journal overlaps that range, omit the calibration flag and
keep the provisioned base. The tagged bench build assumes base zero.

For closed-loop ballast, use the separate [depth trim build](../Documentation/DEPTH_BUOYANCY.md).
It requires D27 surface zero and changes pump behavior. The direct pump
checks below apply to the dry bench build only.

The shared profile enables `BAJOLS_MS5837_30BA` for [water temperature](../Documentation/Sensor_notes/README.md#depth-and-pressure)
at `0x76`. The USB and Serial1 camera builds inherit this flag. Remove it
from a local flags file to omit the sensor. Leaving the flag enabled with
the module disconnected produces an unavailable temperature reading.
USB MPU calibration does not calibrate the MS5837.

The INA228 configuration assumes a 1 mΩ onboard shunt and a monitor strapped to `0x41`.
Set `BAJOLS_INA228_SHUNT_UOHM` to the module’s actual onboard shunt resistance in microohms.
The shared build enables [critical battery evacuation](../Documentation/Wiring/BATTERY_MONITOR.md#critical-battery-evacuation)
at 10.5 V for one second. To use simulated battery telemetry on the bench,
omit both INA228 flags and `BAJOLS_CRITICAL_BATTERY_MV`. See the
[INA228 wiring guide](../Documentation/Wiring/BATTERY_MONITOR.md).
`BAJOLS_BCP_ENABLE_BENCH_CONTROL` enables actuator output.
`BAJOLS_BCP_ENABLE_EEPROM_WRITES` permits the boot-counter and emergency-latch
journal writes required by this profile. The build uses the AVR core's `Wire`
library and the repository's `BajolsProtocol` library. To simulate depth and attitude,
replace both MPU flags with `-DBAJOLS_BCP_DEMO_TELEMETRY`. A configured battery
monitor still supplies live battery telemetry.

Follow the [Mega bench wiring and switch pinout](../Documentation/Wiring/MEGA_ACTUATORS.md#mega-bcp-bench-control-profile).
The profile drives yaw and pitch, allows up to 100% propulsion PWM, and
exercises the ballast pump from the ground-station controls.

1. Connect the ground station at 115200 baud using the provisioned vehicle ID.
2. Close D28 to select PC ownership and verify that the normally closed D29
   stop loop is healthy. If the emergency latch is set, select **Clear emergency
   latch** in the ground station and wait for **Disarmed**.
3. Center all axes and hold Space or the gamepad's left shoulder for one
   continuous second of fresh neutral input, then select **Arm**.
4. Verify control-surface direction and unloaded motor direction. Check that
   Disarm, loss of PC ownership, command timeout and an opened D29 loop each
   stop propulsion and center the servos.
5. Verify Neutral brakes the ballast motor, Positive runs pump-out, and
   Negative runs pump-in. While armed, verify the ground-station Emergency
   stop runs pump-out until surface depth stays confirmed for three seconds.
   Without a valid depth sensor, the 60 second safety limit stops the pump and
   reports failure. Opening D29 stops the pump immediately.

### Mega: use the RF buoy and RS-422 tether

Choose the vehicle profile first. The radio firmware runs on separate boards.

- **Monitoring only.** Add `-DBAJOLS_BCP_USE_SERIAL1` to the writable runtime
  flags. The tagged `firmware-mega-sub-tether-monitor` already selects Serial1.
- **Dry bench with actuators.** In a local copy of [mega-bench.flags](mega-bench.flags),
  **replace** `-DBAJOLS_MPU_USB_CALIBRATION` with `-DBAJOLS_BCP_USE_SERIAL1`.
  Keep the MPU address for live attitude. This build omits EEPROM calibration
  corrections and USB maintenance. USB calibration and Serial1 cannot be combined.

Use the existing vehicle ID and journal base. This Bash example compiles the
bench variant from the shared flags with the example base of zero. Substitute
your local flags file if the board uses different settings.

```sh
flags=$(cat firmware/mega-bench.flags)
flags=${flags/-DBAJOLS_MPU_USB_CALIBRATION/-DBAJOLS_BCP_USE_SERIAL1}
arduino-cli compile --fqbn arduino:avr:mega --libraries firmware/Libraries \
  --build-property "compiler.cpp.extra_flags=$flags" \
  --output-dir build/mega-bench-serial1 firmware/vehicle
```

Upload over the Mega's USB port using the matching build output directory.
The flag moves BCP to **Serial1 at 115200 baud, 8N1**. Connect **D18/TX1** to the
vehicle-side RS-422 line driver's input and **D19/RX1** to its receiver output.
Use a UART interface compatible with the Mega's 5 V logic and follow the
[differential pair and reference wiring](../Documentation/Wiring/RF_BUOY_TETHER.md#tether-endpoint-wiring).

Select the **shore ESP32's USB port** in the ground station and keep the
Mega's provisioned ID as `expected_vehicle_id`. Build the two ESP32s using
the [radio bridge instructions](radio/README.md).
For direct USB BCP, rebuild and upload without `BAJOLS_BCP_USE_SERIAL1`.

## ESP32: initial provisioning

This procedure assumes an **unencrypted classic ESP32 with 4 MB flash** and the
supplied partition map. Encrypted/secure provisioning, other flash sizes and other
partition layouts need a separate reviewed process; do not adapt offsets by guess.

### 1. Load the read-only firmware and confirm the partition map

```sh
ESP32_PORT=/dev/ttyUSB0
arduino-cli upload --fqbn esp32:esp32:esp32 --port "$ESP32_PORT" --input-dir /tmp/bajols-build/esp32-readonly firmware/vehicle
```

The upload uses the sketch's custom partition table. The BCP partition is at
`0x310000` for `0x6000` bytes; default Arduino/Wi-Fi NVS remains separately at
`0x9000`. Never upload a merged image containing a fresh BCP partition over a used
identity, select an erase-all upload option, or issue `erase-flash` as routine setup.
The default firmware does not initialize the dedicated NVS partition, because
NVS recovery itself can mutate flash. Initialization requires writable opt-in.

### 2. Back up the full flash while keeping the application stopped

Use the esptool supplied with the pinned ESP32 core:

```sh
ESPTOOL="$HOME/.arduino15/packages/esp32/tools/esptool_py/5.3.0/esptool"
"$ESPTOOL" --chip esp32 --port "$ESP32_PORT" flash-id
"$ESPTOOL" --chip esp32 --port "$ESP32_PORT" --baud 460800 --after no-reset read-flash 0x0 0x400000 /tmp/esp32-before.bin
wc -c /tmp/esp32-before.bin
```

Confirm physical flash is 4 MB; the backup must contain **4194304 bytes**. Lower
service baud to 115200 if the USB bridge is unreliable. This service baud is
independent of BCP's 115200 baud. `--after no-reset` keeps the application stopped
after the operation. An existing non-erased BCP partition is not an initial target.

### 3. Install the offline NVS encoder and prepare a bundle

```sh
python3 -m venv /tmp/bajols-nvs-tools
. /tmp/bajols-nvs-tools/bin/activate
python3 -m pip install esp-idf-nvs-partition-gen==0.3.0
NVS_GENERATOR="$(python3 -c 'import esp_idf_nvs_partition_gen.nvs_partition_gen as module; print(module.__file__)')"
python3 firmware/tools/provision_esp32.py prepare --initial-provision --input /tmp/esp32-before.bin --generate-id --nvs-generator "$NVS_GENERATOR" --output /tmp/esp32-provision
```

The offline tool requires a complete backup and an entirely erased BCP partition.
It emits:

- `bajols-nvs.bin`: the **only** flashable image, exactly 24 KB.
- `journal.csv`: six 32-byte blobs in namespace `journal`, keys `r0` through `r5`.
- `journal-records.bin`: the shared 192-byte logical journal, **not** a flash image.
- `manifest.json` and `REVIEW.txt`: identity, initial latched state, partition map,
  source/encoder/content hashes and the ground-station ID setting.

The encoder is Espressif's official generator, not a home-grown NVS implementation.
Keep its version/environment and exact source file for verification. A failed
preparation leaves its directory for inspection; use a new output path after
resolving the error. Never reuse an ID from a simulator or another physical board.

### 4. Review, manually program the partition, then verify full readback

These are deliberate flash-write commands after reviewing the board and bundle.
They program **only** the dedicated BCP partition, not default NVS or the full chip.

```sh
"$ESPTOOL" --chip esp32 --port "$ESP32_PORT" --baud 460800 --after no-reset write-flash 0x310000 /tmp/esp32-provision/bajols-nvs.bin
"$ESPTOOL" --chip esp32 --port "$ESP32_PORT" --baud 460800 --after no-reset read-flash 0x0 0x400000 /tmp/esp32-after.bin
python3 firmware/tools/provision_esp32.py verify --original /tmp/esp32-before.bin --readback /tmp/esp32-after.bin --manifest /tmp/esp32-provision/manifest.json --nvs-generator "$NVS_GENERATOR"
```

Verification regenerates the expected NVS image, checks identity/layout/hashes,
compares the full BCP partition and rejects changes anywhere else in flash. Keep
runtime writes disabled until this passes. The tool has no hardware-writing API.

### 5. Compile and manually upload the writable runtime

**EEPROM base is logical zero on ESP32**, not `0x310000`. The provisional 3000 ms
storage timeout includes worker scheduling, NVS commit and readback. Validate
worst-case timing, including flash garbage collection, for the actual board.

```sh
arduino-cli compile --fqbn esp32:esp32:esp32 --libraries firmware/Libraries --output-dir /tmp/bajols-build/esp32-live --build-property 'compiler.cpp.extra_flags=-DBAJOLS_BCP_ENABLE_EEPROM_WRITES -DBAJOLS_BCP_EEPROM_BASE=0 -DBAJOLS_BCP_WRITE_TIMEOUT_MS=3000' firmware/vehicle
arduino-cli upload --fqbn esp32:esp32:esp32 --port "$ESP32_PORT" --input-dir /tmp/bajols-build/esp32-live firmware/vehicle
```

The boot counter advances before a session can be established. NVS recovery may
write within the dedicated partition only after this explicit opt-in. Neither the
application nor the storage adapter erases/recreates a failed journal. Initial
image verification is no longer applicable after the first runtime advance.

## Connect the ground station

For direct USB, use the vehicle board's USB serial port. For the experimental
RF tether, use the shore ESP32's USB serial port and the submarine's provisioned
ID. Submarine identity and BCP authorization remain end to end.
[Mega RF tether setup](#mega-use-the-rf-buoy-and-rs-422-tether)

Copy the appropriate bundle's vehicle ID into a separate YAML configuration:

```yaml
schema_version: 1
transport: serial
expected_vehicle_id: "COPY_THE_32_HEX_CHARACTERS_FROM_THE_MANIFEST"
baud_rate: 115200
```

A Mega commonly appears as `/dev/ttyACM0`, a USB-UART ESP32 as `/dev/ttyUSB0`,
and Windows boards as `COM3` or similar. Use the physical vehicle ID from the
manifest. Open the ground station and use **Load YAML…** to select the file while
disconnected, then select the vehicle's port from the top-bar dropdown. Linux lists
only `/dev/ttyUSB*` and `/dev/ttyACM*`; Windows lists `COM*`. A legacy YAML
`port` field is ignored. To supply the file at startup from a source checkout, run:

```sh
dotnet run --project groundstation/Bajols.GroundStation -- --config /absolute/path/to/vehicle.yaml
```

Close other serial applications and press **Connect**. Check the
[sensor map](../Documentation/Sensor_notes/README.md) for available readings.
For simulated depth and attitude, replace both MPU definitions with
`-DBAJOLS_BCP_DEMO_TELEMETRY` on the USB bench profile. The
standard writable runtime keeps Arm unavailable and retains an initially latched
emergency. For the Mega bench build, follow the arming sequence above. Board reset logs are not BCP telemetry.

## Troubleshooting

- **No handshake:** the default build is deliberately read-only. Check writable
  definitions, provisioned records, selected port and board-specific storage base.
  ESP32 also needs the supplied partition table and all six NVS blobs.
- **Vehicle ID mismatch:** copy the physical board's manifest ID, not the simulator
  ID or its USB serial number. Do not solve this by reprovisioning a used journal.
- **Connected but Arm unavailable:** the standard runtime has actuator output
  disabled. On the Mega bench build, check PC ownership, the stop loop and
  emergency latch, then qualify neutral input before arming.
- **No instrument values:** check the compiled profile and open **Vehicle diagnostics**
  on the bench build. A configured but missing monitor reports unavailable.
  The shared bench profile reads MS5837 temperature only. A blank depth
  gauge is expected even when the temperature reading is valid.
- **Dump/image rejected:** verify exact sizes and use the matching platform tool.
  An occupied target requires service review, not erase-all or a force option.
- **NVS encoder import fails:** run preparation and verification in the same pinned
  venv, with `--nvs-generator` pointing to the package source shown above.

## Persistence implementation and verification limits

Mega uses asynchronous native EEPROM byte writes with paired CRC-protected
records. ESP32 uses a fixed-storage FreeRTOS worker and NVS blob commits. The
portable byte facade stages payload only under a durably invalidated record
marker. It commits a full record when invalidating or setting the final marker,
then verifies the durable mirror. A paired boot update needs four record commits,
not 67 NVS commits. The six record blobs and the journal checks remain separate:
one NVS key write is not treated as an atomic update of both paired records.

NVS/flash can stall instruction fetch/cache even with I/O on another task. Worker
separation is not a hard real-time or brownout guarantee. Missing blobs, worker
failure, readback mismatch and timeouts inhibit startup/control; no automatic erase
or fallback provisioning occurs. Wear/garbage collection, power loss, media faults,
interrupt latency and independent emergency hardware still require actual-board
validation before powered control. The native tests model journal boundaries and
record completion, not NVS's internal flash implementation or anti-rollback.

```sh
python3 firmware/tests/bcp/run_native_tests.py
python3 firmware/tests/bcp/run_native_tests.py --sanitize
python3 firmware/tests/bcp/nvs_generator_smoke.py
```

Run the last command in the NVS-generator venv. Native tests include byte-journal
power cuts, 450 record-backed boot cuts, 220 clear cuts, record readback failures,
read-only refusal and offline provisioning/collateral-write rejection. The smoke
test uses the real pinned encoder on synthetic flash backups, without hardware.
The Compile Sketches workflow retains Mega coverage; Compile ESP32 Firmware checks
read-only/demo-writable vehicle builds and portable fixtures. Compile/test success
is not permission to flash or a claim of physical safety validation.

References: [Espressif NVS](https://docs.espressif.com/projects/esp-idf/en/v5.5.4/esp32/api-reference/storage/nvs_flash.html),
[Espressif NVS generator](https://docs.espressif.com/projects/esp-idf/en/v5.5.4/esp32/api-reference/storage/nvs_partition_gen.html),
[esptool commands](https://docs.espressif.com/projects/esptool/en/latest/esp32/esptool/basic-commands.html).
