# Two-Mega random dive bench test

A second Mega 2560 acts as the BCP controller for the sub Mega on a dry bench.
It varies forward thrust, yaw, and dive effort every 1.5–4 seconds until stopped.
Forward effort ranges from 25–100%, yaw from −30% to +30%, and dive from −25% to
+25%. The sketch sends movement every 50 ms. It exercises the control surfaces
and propulsion without sending ballast commands.

Remove the propeller and keep actuator power off for the initial checks. On the
sub Mega use the [provisioned actuator bench build](../../../BUILD_AND_PROVISION.md#mega-compile-and-upload-with-actuator-writes)
with the [Serial1 bench flags](../../../BUILD_AND_PROVISION.md#mega-use-the-rf-buoy-and-rs-422-tether).
Replace the USB calibration flag with `-DBAJOLS_BCP_USE_SERIAL1`. Use the EEPROM base
from that board's manifest and wire its
[bench switches](../../../../Documentation/Wiring/MEGA_ACTUATORS.md#mega-bcp-bench-control-profile).
Select PC ownership (D28 closed) and verify the emergency-stop loop (D29) is
closed. If the sub reports an emergency latch, send **c** from the controller
after reset. Wait for confirmation that the sub is disarmed, then reset the
controller and send **g** to start a separate run.

| Controller Mega | Sub Mega |
| --- | --- |
| D18 (TX1) | D19 (RX1) |
| D19 (RX1) | D18 (TX1) |
| GND | GND |

Power each board separately. Leave the 5 V pins unconnected. Serial1 carries
BCP at 115200 baud, 8N1. The controller Mega’s USB serial port accepts operator
commands and prints diagnostics.

Set `kVehicleId` in [the sketch](BcpRandomDive.ino) to the 32 hexadecimal digits
from the sub Mega’s provisioning manifest. Build and upload to the **controller**
Mega from the repo root:

```sh
arduino-cli compile --fqbn arduino:avr:mega --libraries firmware/Libraries \
  --output-dir /tmp/bajols-build/mega-random-dive firmware/tests/sketches/BcpRandomDive
arduino-cli upload --fqbn arduino:avr:mega --port "$CONTROLLER_PORT" \
  --input-dir /tmp/bajols-build/mega-random-dive firmware/tests/sketches/BcpRandomDive
```

Open the controller’s USB Serial Monitor at 115200 baud and send **g**. The
controller verifies the vehicle identity, establishes a session, sends neutral
input, and requests Arm once the sub reports that the arming checks have passed.
The monitor echoes the start request, Serial1 Hello and SessionConfirm attempts,
and the first replies and vehicle status. Repeated Hello lines followed by a
timeout mean the controller received no matching reply.
It starts the first leg after receiving Armed status and a matching fresh
control ticket.
The monitor prints the selected duration, thrust, yaw, and pitch effort for
each leg.

Send **x** to stop movement and request Disarm. The sub’s physical stop remains
available. The controller ends the run on lost status, expired tickets, lost
ownership, or a vehicle safety restriction. After a stop, reset the controller
and send **g** again for a new run. Resolve any vehicle failsafe on the sub
before restarting.
