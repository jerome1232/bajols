# Two-Mega USB serial bridge

Flash this sketch to the bench control Mega. It forwards raw BCP bytes in
both directions between USB serial and Serial1 at 115200 baud, 8N1. The
ground station establishes its BCP session with the sub Mega and sends all
commands. Both bridge ports carry only binary BCP.

Use the [Serial1 bench firmware](../../../BUILD_AND_PROVISION.md#mega-use-the-rf-buoy-and-rs-422-tether) on the sub Mega and connect D18/TX1 to the
other board's D19/RX1 in each direction. Connect GND to GND. In the ground
station's serial YAML, use the bench control Mega's USB port and the sub
Mega's provisioned vehicle ID. Close Serial Monitor before using Connect.

From the repo root, compile and upload to the bench control Mega:

```sh
arduino-cli compile --upload --fqbn arduino:avr:mega --port "$CONTROLLER_PORT" \
  --libraries firmware/Libraries firmware/tests/sketches/BcpSerialBridge
```

Flash [BcpRandomDive](../BcpRandomDive/README.md) to return to standalone
random maneuvers.
