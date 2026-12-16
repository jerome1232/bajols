# BCP radio bridge

Both the Arduino Mega 2560 and classic ESP32 Dev Module support the USB shore
and UART buoy profiles. The buoy UART connects to the full-duplex tether
transceiver. Both ends use Adafruit
RFM69HCW 900 MHz breakouts configured for 915 MHz (product 3070).
For direct actuator checks, start with the
[Mega USB serial bench build](../BUILD_AND_PROVISION.md#mega-compile-and-upload-with-actuator-writes).

| Adafruit breakout pin | ESP32 connection | Mega 2560 connection |
|---|---|---|
| SCK | 18 | D52 |
| MISO | 19 | D50 |
| MOSI | 23 | D51 |
| CS | 27 | D53 |
| G0 (IRQ) | 26 | D2 |
| RST | 25 | D9 |
| VIN | Regulated 3.3 V with at least 150 mA available for the breakout | 5 V |
| GND | Common ground | Common ground |

The Adafruit breakout has onboard regulation and level shifting for 5 V
operation with the Mega. [Adafruit breakout pinouts](https://learn.adafruit.com/adafruit-rfm69hcw-and-rfm96-rfm95-rfm98-lora-packet-padio-breakouts/pinouts)

[RFM69HCW datasheet](../../datasheets/rfm69hcw.pdf) ·
[Adafruit breakout guide](../../datasheets/adafruit-rfm-breakouts-guide.pdf) ·
[ESP32-WROOM-32 datasheet](../../datasheets/esp32-wroom-32.pdf) ·
[Mega 2560 Rev3 board reference](../../datasheets/arduino-mega-2560-rev3.pdf)

Leave EN unconnected for normal operation. Fit a matched 915 MHz antenna at each
breakout. Connect buoy TX to the line-driver input and buoy RX to the
line-receiver output. Use a transceiver with logic levels compatible with the
buoy board.

| Buoy board | TX | RX | UART logic |
|---|---|---|---|
| Classic ESP32-WROOM Dev Module | GPIO17 | GPIO16 | 3.3 V |
| Arduino Mega 2560 (Serial1) | D18 | D19 | 5 V |

On either shore adapter use the board's USB data port. Both serial links use
115200 baud, 8N1, without flow control.

## Build

Install Arduino AVR Boards 1.8.8 or Arduino-ESP32 3.3.9 using the
[firmware toolchain instructions](../BUILD_AND_PROVISION.md). From the repo
root, run the following commands.

```sh
arduino-cli lib install RFM69_LowPowerLab@1.6.0

arduino-cli compile -b arduino:avr:mega --libraries firmware/Libraries \
  --output-dir /tmp/bajols-rf-mega-shore firmware/radio

arduino-cli compile -b arduino:avr:mega --libraries firmware/Libraries \
  --build-property 'build.extra_flags=-DBAJOLS_RF_BUOY=1' \
  --output-dir /tmp/bajols-rf-mega-buoy firmware/radio

arduino-cli compile -b esp32:esp32:esp32 --libraries firmware/Libraries \
  --output-dir /tmp/bajols-rf-shore firmware/radio

arduino-cli compile -b esp32:esp32:esp32 --libraries firmware/Libraries \
  --build-property 'build.extra_flags=-DBAJOLS_RF_BUOY=1' \
  --output-dir /tmp/bajols-rf-buoy firmware/radio
```

Flash the corresponding build to each board. In the serial YAML, set `port` to
the shore adapter's serial port and `expected_vehicle_id` to the ID of the actual
BCP vehicle or test peer. Select the file with **Load YAML…** before connecting.
For a USB-to-USB transport check with actuators disabled, wire the buoy's UART to a USB-UART
adapter with matching logic levels, TX/RX crossed and common ground, then attach a BCP test peer to
that port. For a tethered Mega, build its vehicle firmware with
[`BAJOLS_BCP_USE_SERIAL1`](../BUILD_AND_PROVISION.md#mega-use-the-rf-buoy-and-rs-422-tether)
and connect Serial1 to the vehicle-side line transceiver. If starting from
the USB bench flags, remove `BAJOLS_MPU_USB_CALIBRATION` when selecting Serial1.

## Still photos

Both [camera options](../../Documentation/DIVE_CAMERA.md#build-the-camera-firmware)
send JPEG fragments over the existing BCP link. Switching between ArduCAM
and Adafruit #397 only changes the Mega build and camera wiring. Keep
`--serial1` on the Mega for tether operation. The VC0706 uses Serial2 locally.
A request fits one RF slot and a full reply uses two. A nonempty queue
rejects arriving photo traffic. The station retries missing replies.

## Signal strength

Rebuild and upload **both bridges** and run the updated ground station.
Vehicle firmware and the tether pinout stay the same. The dashboard shows
the latest received signal strength for each direction in dBm.

| Label | RF path | Receiver |
| --- | --- | --- |
| RX | Buoy → shore | Shore measures the accepted reply |
| TX | Shore → buoy | Buoy measures the accepted poll and returns the reading |

A value closer to zero is stronger. TX measures what reached the buoy.
The configured transmitter output remains 0 dBm. TX also depends on a
successful return trip. A dash means there has been no fresh reading for
that direction in the past second. Busy slots can delay TX feedback.
RSSI alone cannot establish packet delivery or vehicle connectivity.

## RF transport

Use a matched pair with the built-in 915 MHz FSK profile, 250 kbit/s nominal
rate, 0 dBm initial transmit power, network ID 73, shore node 1, buoy node 2.
The shore sends a poll even when idle and allows 10 ms for a reply after
transmission. The buoy starts its reply 2–4 ms after servicing the poll.

The application header has one version/flags byte (0x10, plus start bit 0
and end bit 1) and a little-endian 32-bit slot counter. The shore increments
the counter per poll from a random startup value. The buoy echoes it. A
payload carries up to 56 bytes of one BCP frame, allowing a 116-byte frame
to span three consecutive slots. Empty polls carry only a header. An idle buoy
reply can add a single byte containing the magnitude of its poll RSSI
(1–128 for −1 to −128 dBm). It has neither fragment flag. A single byte
cannot be a valid unflagged continuation, which must fill all 56 bytes.
Feedback takes no additional slot and never displaces a queued fragment.
Lost slots break reassembly. There are no RF retransmissions. A poll reply
indicates RF activity. Command acceptance comes from the vehicle's BCP results.

The shore reports fresh samples to USB at most four times per second
between frames, when the serial queue is empty. Its local diagnostic uses
the BCP envelope with type `0xF0`, session and sequence zero and two bytes
in RX, TX order. Zero means no new sample in that direction. Both bridges
filter this type out of forwarded traffic. The ground station processes it
independently of vehicle sequence numbers and status freshness.

Both bridges forward only complete, CRC-valid vehicle frames, byte for byte.
Each direction has bounded queues and a 50 ms local frame lifetime through
admission and scheduling. Disarm and emergency-stop frames clear queued
replaceable traffic and join the remaining FIFO. Keep bench tests
actuator-disabled while measuring throughput, latency, lost fragments, radio
resets, unplugged links and vehicle timeout behavior. The RF link carries
plaintext and provides no peer authentication. The network ID and CRC are
for packet filtering and error detection. Select the operating profile for the
region and deployment before field use.

See the [buoy and tether wiring guide](../../Documentation/Wiring/RF_BUOY_TETHER.md).
