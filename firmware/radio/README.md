# BCP radio bridge

The default build is a USB shore adapter for either an Arduino Mega 2560 or
a classic ESP32 Dev Module. The ESP32 buoy build forwards to a 3.3 V UART
connected to the full-duplex tether transceiver. Both ends use Adafruit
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

Leave EN unconnected for normal operation. Fit a matched 915 MHz antenna at each
breakout. The buoy uses GPIO17 (TX) to the line-driver input and GPIO16 (RX) from
the line-receiver output. These pins
assume a classic ESP32-WROOM board. On either shore adapter use the board's USB
data port. Both serial links use 115200 baud, 8N1, without flow control.

## Build

Install Arduino AVR Boards 1.8.8 or Arduino-ESP32 3.3.9 using the
[firmware toolchain instructions](../BUILD_AND_PROVISION.md). From the repo
root, run the following commands.

```sh
arduino-cli lib install RFM69_LowPowerLab@1.6.0

arduino-cli compile -b arduino:avr:mega --libraries firmware/Libraries \
  --output-dir /tmp/bajols-rf-mega-shore firmware/radio

arduino-cli compile -b esp32:esp32:esp32 --libraries firmware/Libraries \
  --output-dir /tmp/bajols-rf-shore firmware/radio

arduino-cli compile -b esp32:esp32:esp32 --libraries firmware/Libraries \
  --build-property 'build.extra_flags=-DBAJOLS_RF_BUOY=1' \
  --output-dir /tmp/bajols-rf-buoy firmware/radio
```

Flash the corresponding build to each board. In the serial YAML, set `port` to
the shore adapter's serial port and `expected_vehicle_id` to the ID of the actual
BCP vehicle or test peer. Select the file with **Load YAML…** before connecting.
For a USB-to-USB transport check with actuators disabled, wire the buoy's UART to a 3.3 V USB-UART
adapter with TX/RX crossed and common ground, then attach a BCP test peer to
that port. For a tethered Mega, build its vehicle firmware with
[`BAJOLS_BCP_USE_SERIAL1`](../BUILD_AND_PROVISION.md#mega-use-the-rf-buoy-and-rs-422-tether)
and connect Serial1 to the vehicle-side line transceiver.

## RF transport

Use a matched pair with the built-in 915 MHz FSK profile, 250 kbit/s nominal
rate, 0 dBm initial transmit power, network ID 73, shore node 1, buoy node 2.
The shore sends a poll even when idle and allows 10 ms for a reply after
transmission. The buoy starts its reply 2–4 ms after servicing the poll.

The application header has one version/flags byte (0x10, plus start bit 0
and end bit 1) and a little-endian 32-bit slot counter. The shore increments
the counter per poll from a random startup value. The buoy echoes it. A
payload carries up to 56 bytes of one BCP frame, allowing a 116-byte frame
to span three consecutive slots. Empty polls and replies carry only a header.
Lost slots break reassembly. There are no RF retransmissions. A poll reply
indicates RF activity. Command acceptance comes from the vehicle's BCP results.

Both bridges forward only complete, CRC-valid BCP frames, byte for byte.
Each direction has bounded queues and a 50 ms local frame lifetime through
admission and scheduling. Disarm and emergency-stop frames clear queued
replaceable traffic and join the remaining FIFO. Keep bench tests
actuator-disabled while measuring throughput, latency, lost fragments, radio
resets, unplugged links and vehicle timeout behavior. The RF link carries
plaintext and provides no peer authentication. The network ID and CRC are
for packet filtering and error detection. Select the operating profile for the
region and deployment before field use.

See the [buoy and tether wiring guide](../../Documentation/Wiring/RF_BUOY_TETHER.md).
