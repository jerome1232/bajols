# Still photos over the existing tether and radio

The ground station requests one **320 × 240 JPEG every five seconds** from
a camera-equipped Mega. The same BCP frames travel over USB or the existing
full-duplex Serial1 / RS-422 and RFM69 link. No Ethernet or extra pair is
required. The RF transport is plaintext. Anyone receiving the traffic may
be able to reconstruct the photographs.

## Try it without a camera

1. [Start the simulator](../groundstation/README.md#operate-the-simulator)
   and connect. Select **Camera** on the dashboard. The changing numbered
   colour bars identify synthetic images.
2. Choose **160 × 120**, **320 × 240** or **640 × 480** and a whole-second
   interval from **1 to 300**. Select **Apply**. Settings last until the
   desktop application exits. Changing size discards an unfinished photo.
3. Select **Record dive** to save each photo completed from then on. Closing
   the preview keeps recording. The dashboard button shows recording status.
   Return focus to the dashboard to resume operator input.
4. Select **Stop recording** or disconnect. The station finishes any pending
   write. Reconnecting starts with recording off. Stopping and resuming on
   one connection uses the same folder.

Look in your operating system's Pictures folder under
`BAJOLS/Dives/<UTC time>-<unique ID>/` or `BAJOLS/Simulator/` for test shots.
The preview shows the path, saved count and write failures. Each JPEG filename
contains its UTC receipt time and photo number. A final `.jpg` appears only
after the temporary `.part` file has been written. A write error stops
recording and leaves preview available. The displayed age is time since
receipt. Transmission adds delay before a picture appears.

## Connect one vehicle camera

Choose one driver when building the Mega firmware. Both use the same
ground station controls and BCP messages. The standard Mega build omits
both drivers. The [build commands](#build-the-camera-firmware) below
default to ArduCAM, so include `--camera vc0706` for Adafruit #397.

### Adafruit #397 (VC0706)

Use Serial2 at the factory 38400 baud, 8N1. Serial1 remains available for
the tether and Serial3 for the sonar. With power disconnected, wire by
signal using [Adafruit’s guide](../datasheets/adafruit-ttl-serial-camera.pdf).
The [VC0706 command reference](../datasheets/vc0706-protocol.pdf) describes
the serial transactions used by the [driver](../firmware/vehicle/src/telemetry/vc0706.h).

| Camera signal | Mega 2560 |
| --- | --- |
| VCC | Regulated 5 V (camera draws about 75 mA) |
| GND | Common ground |
| TX | D17 (RX2) |
| RX | D16 (TX2) through a voltage divider |
| NTSC video | Leave disconnected for JPEG capture |

Connect D16 through 10 kΩ to camera RX and another 10 kΩ from camera RX
to ground. Never drive camera RX directly from the Mega’s 5 V output.

```text
Mega D16 (TX2) ── 10 kΩ ──┬── Camera RX
                          └── 10 kΩ ── GND
Mega D17 (RX2) ────────────── Camera TX
```

The VC0706 build advertises camera support even when unplugged.
Communication starts with the first photo request. The driver resumes
capture, sets the size, waits 250 ms and freezes a frame for reading.
It leaves the frame frozen until the next request. BAJOLS uses only
the JPEG interface on the [Adafruit #397](https://www.adafruit.com/product/397).

### ArduCAM Mini 2MP Plus (default)

Use the **ArduCAM Mini 2MP Plus with OV2640 and onboard FIFO**.
Check the [B0067 pin definitions and dimensions](../datasheets/arducam-b0067.pdf)
against your board. A bare
parallel OV2640 module lacks the SPI controller used here. Connect to the
vehicle Mega, separate from the shore and buoy radios.

| Camera signal | Mega 2560 |
| --- | --- |
| CS | D53 |
| SCK | D52 |
| MOSI | D51 |
| MISO | D50 |
| SDA, SCL | D20, D21 on the shared I²C bus, sensor address `0x30` |
| GND | Common ground |

Check supply and logic voltage against the specific breakout before wiring VCC
or connecting the shared bus. The firmware probes the SPI test register and
sensor ID during startup. If either fails, it omits the camera capability.
Check wiring and reset the Mega before reconnecting.

## Build the camera firmware

Install the [AVR toolchain](../firmware/BUILD_AND_PROVISION.md#toolchains)
and Python 3. From the repository root, choose one build.

```sh
# Adafruit #397 over USB or the Serial1 tether
python3 firmware/tools/build_camera.py --camera vc0706 --output build/vc0706-usb
python3 firmware/tools/build_camera.py --camera vc0706 --serial1 --output build/vc0706-serial1

# ArduCAM over USB, with the existing sensor calibration interface
python3 firmware/tools/build_camera.py --output build/camera-usb

# ArduCAM over Serial1, for the tether or two-Mega bridge
python3 firmware/tools/build_camera.py --serial1 --output build/camera-serial1
```

All four commands compile the **actuator-enabled dry bench profile**. They do not
upload firmware or provision EEPROM. Match the journal base and sensors
to your hardware using `--flags path/to/local-usb.flags` if the
[shared profile](../firmware/mega-bench.flags) differs. Only the ArduCAM build adds
`BAJOLS_CAMERA_CS=53` and extracts the [source ZIP](../firmware/vendor/ArduCAM-OV2640.zip)
into a temporary directory. Serial1 omits USB calibration and stored corrections.
The normal builds remain camera-free.

### Upload the selected build

Follow the [Mega bench prerequisites](../firmware/BUILD_AND_PROVISION.md#mega-compile-and-upload-with-actuator-writes).
Use a provisioned Mega with the propeller removed and actuator power
disconnected. Set `MEGA_PORT` to its USB serial port. Skip the standard
compile command because the helper already compiled the camera firmware.

For the Adafruit USB build, run the following from the repository root.
For any other build, replace `build/vc0706-usb` with the directory you
passed to `--output`.

```sh
arduino-cli upload --fqbn arduino:avr:mega --port "$MEGA_PORT" \
  --input-dir build/vc0706-usb firmware/vehicle
```

For RF tests, use [bridges with photo support](../firmware/radio/README.md#still-photos).
Switching camera drivers requires no changes to those bridges.
Leave actuator power disconnected during initial link checks. Verify picture
age and status freshness under load before increasing resolution or frequency.

## Verify the Adafruit camera on the bench

1. Start with the VC0706 USB build and actuator power disconnected.
   Connect the ground station to the Mega at **115200 baud**. The separate
   camera connection stays at **38400 baud**.
2. Open **Camera** and use 320 × 240 at five seconds. Move an object in
   front of the lens. Check that the photo number advances, the image
   changes and the receipt age resets with each completed frame.
3. Try 160 × 120 and 640 × 480. Select **Apply** after each change.
   Record two photos, stop recording and open the saved JPEGs.
4. For tether testing, upload the VC0706 build with `--serial1`.
   Leave the camera on Serial2 and repeat the checks over the link.

| Symptom | What to check |
| --- | --- |
| No camera capability | Confirm the uploaded build came from the VC0706 output directory. Reconnect after uploading. |
| Capture failed over USB | Check 5 V, common ground, TX/RX direction, the divider and the camera’s factory baud rate. Try 160 × 120 to rule out an oversized frame. |
| Old photo remains visible | Check the receipt age and status. The preview retains the last completed JPEG after a failure. |
| USB works but tether times out | Check the Serial1 build, vehicle status freshness and bridge traffic. Try smaller photos. |

The [native tests](../firmware/tests/bcp/vc0706_tests.cpp) use a simulated
serial port. Run `python3 firmware/tests/bcp/run_native_tests.py` from the
repository root. Physical VC0706 capture and timing remain unverified.

## Throughput and failure handling

Only one photo is in flight. Five seconds is a target between capture starts.
Slow transfers delay the next capture without queuing a backlog. Each full
reply carries 84 JPEG bytes. At one request every 35 ms the ideal ceiling is
2,400 JPEG bytes/s before capture delay, losses or other traffic. A 15 KB
shot already exceeds five seconds at that rate. Try a lower resolution
when the link is slow. Both drivers reject frame lengths over 65,535 bytes.

The station waits for fresh vehicle status and an idle writer. Busy firmware
and bridge queues may discard photo traffic. Missing fragments trigger bounded
retries. A failed capture keeps the previous image and its receipt time on
screen. See the [BCP extension](../protocol/BCP_V1_DRAFT.md#17-still-photographs).
No physical frame rate or RF range has been verified.
