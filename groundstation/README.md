# BAJOLS ground station

A .NET 10/Avalonia desktop ground station for Ubuntu/GNOME and Windows. It includes
BCP encoding, explicit session establishment, validated YAML configuration, a serial
adapter, a simulated peer, keyboard, trackpad and gamepad input, and a live
status dashboard.
It starts disconnected and never automatically connects, clears failsafe or arms.
Load a YAML configuration before connecting.

## 1. Bench test actuators over USB serial

Use the [Mega USB bench build](../firmware/BUILD_AND_PROVISION.md#mega-compile-and-upload-with-actuator-writes).
Load a [serial YAML](../firmware/BUILD_AND_PROVISION.md#connect-the-ground-station)
with the Mega’s USB port and the provisioned vehicle ID. Press **Connect**, select
PC ownership on the Mega, then follow the bench arming sequence in the build guide.

### RF signal strength

With [updated radio bridges](../firmware/radio/README.md#signal-strength),
the dashboard header shows **RX** (buoy signal at shore) and **TX** (shore
signal at the buoy). A reading of −60 dBm is stronger than −85 dBm.
Each reading changes to a dash after one second without a sample. The
readout appears after the first radio report and clears on disconnect.
Direct USB and simulator sessions have no RF readings.

### Water temperature and battery usage

The [Mega bench profile](../Documentation/Sensor_notes/README.md#mega-bench-telemetry-slots)
shows **Water** in °C above estimated RPM. A dash means the sample is
missing, stale or invalid. Check the [MS5837 wiring and build flag](../Documentation/Sensor_notes/README.md#depth-and-pressure).
The shared dry bench profile reads temperature only. With the
[depth-controlled build](../Documentation/DEPTH_BUOYANCY.md), establish
surface zero before arming. Center thrust and dive planes for passive trim.
Watch the buoyancy action and estimate in **Vehicle status**.

The opposite side shows voltage, current and **mAh used** since the INA228
counter started. The display omits Wh. See the [battery guide](../Documentation/Wiring/BATTERY_MONITOR.md#charge-used-and-estimated-remaining)
to estimate remaining charge. In the simulator, expect **Water 18.25 °C SIM**
and dashes for current and charge. The simulator provides voltage only for
the battery.

### Dive camera

Select **Camera** to preview still photos. The default is 320 × 240 with
a five-second target interval. Both Adafruit #397 and ArduCAM use the
same controls. Select the driver when building the Mega firmware.
With the Adafruit build, check that the photo number advances to confirm
the camera is responding.
Change resolution or interval and select **Apply**. **Record dive** saves new
photos until stopped or disconnected. Use the simulator for a numbered test
card. See [camera setup and recording](../Documentation/DIVE_CAMERA.md).

### Sensor calibration

For mounting, gyro bias or compass alignment, disconnect actuator power and
the normal session. Use **Sensor calibration…** with the Mega directly over
USB. Follow the [capture and save procedure](../firmware/vehicle/README.md#usb-sensor-calibration-on-the-mega-2560).
The Serial1 vehicle build omits this maintenance interface and stored corrections.

### Vehicle diagnostics

Open **☰ → Vehicle diagnostics…** to view the Mega's live bench readings
alongside the dashboard. Opening the window releases held control input.
Return focus to the dashboard to use the controls. The dialog shares the
existing serial connection and sends no commands.

The emergency latch section lists current blockers. Check the D28 ownership
selector, D29 stop loop, PCA9685 fault and EEPROM journal separately. An
open stop loop and a shield failure can each assert stop. After a shield
fault, correct the hardware issue and restart the Mega before requesting a
clear. A verified journal describes the BCP records only. Motion, compass and
battery rows report the most recent sensor acquisition, independently of
whether attitude estimation has initialized. Missing or old diagnostics
show as unknown. Older firmware requires an updated bench build for these
readings.

## 2. Bench test with RF modules

For the RFM69HCW bridge, set the serial YAML’s `port` to the shore ESP32’s USB
serial port and keep `expected_vehicle_id` set to the provisioned BCP peer’s ID.
Load the YAML before connecting. [Radio bridge builds and bench setup](../firmware/radio/README.md#build) · [RF and tether wiring](../Documentation/Wiring/RF_BUOY_TETHER.md)

## Provision a Mega 2560

While disconnected, select **Provision Mega…**. Use a classic Uno running
ArduinoISP and follow the [ISP wiring instructions](../firmware/BUILD_AND_PROVISION.md#dump-the-mega-eeprom-using-an-uno-as-isp).
Enter the **Uno’s** USB serial port and choose **Read EEPROM**. The app checks
the Mega’s chip signature and reports whether EEPROM bytes 0–191 are erased.

Review the proposed vehicle ID, then choose **Provision Mega…** in the dialog
and select a local folder. The app saves a full EEPROM backup, sparse provisioning
image, and manifest. It rereads the target before programming and verifies all
4,096 bytes after writing the journal. The new identity starts with the emergency
latch set. To create a ground-station configuration, enter the serial port the
ground station will use to connect to the vehicle and select **Generate YAML**.
The app saves `vehicle.yaml` alongside the EEPROM backup with the verified
vehicle ID. Open it with **Load YAML…**. Load the writable vehicle firmware for
EEPROM base 0.

To deliberately replace an occupied journal at EEPROM base 0, check **Start
fresh and replace the existing identity and journal**, then choose **Reprovision
Mega…**. The app backs up the original EEPROM, writes a new vehicle ID and
journal in bytes 0–191, and verifies the remaining bytes against the backup.
Load the generated YAML or update the ground station’s expected vehicle ID.

## Build, test and run

Install a .NET 10 SDK. From this directory:

```sh
dotnet restore Bajols.GroundStation.slnx --locked-mode
dotnet build Bajols.GroundStation.slnx --configuration Release --no-restore
dotnet test Bajols.GroundStation.slnx --configuration Release --no-build --no-restore
dotnet run --project Bajols.GroundStation
```

Run the desktop application in a graphical session. CI builds/tests on Linux and
Windows; headless desktop tests do not need a display server. The Linux serial test
uses a pseudo-terminal, not vehicle hardware; Windows needs a real loopback device
for the equivalent driver test and explicitly skips that Linux-only test.

`global.json` accepts stable .NET 10 feature bands. Pinned package lock files include
Avalonia 12.1.6, System.IO.Ports 10.0.0 and YamlDotNet 18.1.0. Update lock files
intentionally when changing dependencies.

## Install packaged builds

The packaging workflow builds an x64 Windows installer (`.exe`), x64 (`amd64`)
and ARM64 Debian packages (`.deb`), and an x64 Fedora-compatible RPM (`.rpm`).
For a Git Flow release, merge the release branch into `main` and back into
`develop`. Tag the release commit on `main` and push the tag, for example
`git tag -a v1.2.3 -m "Release v1.2.3"` followed by `git push origin v1.2.3`.
Tags such as `v1.2.3` and `v1.2.3-rc.1` trigger **Publish BAJOLS** in
GitHub Actions. Download the installer for your platform from **Assets** on
the GitHub release for that tag. The workflow run also retains the packages
as Actions artifacts.
[Workflow source](../.github/workflows/publish-groundstation.yml)

Run the Windows installer, or install the downloaded Linux package with
`sudo apt install ./<package>.deb` or `sudo dnf install ./<package>.rpm`.
On Linux, open **BAJOLS Ground Station** from the application menu or run
`bajols-groundstation`. Each package bundles .NET. Keep your YAML file
separately and select it with **Load YAML…** after launch. The Windows installer
includes the x64 SDL2 runtime required for gamepad support.

## Operate the simulator

1. Select the [simulator YAML](Bajols.GroundStation/station.yaml) with **Load YAML…**,
   then press **Connect**. The ground station checks the simulator vehicle ID.
   Status changes from unconfirmed to confirmed and telemetry is marked SIM.
2. Hold **Space** with forward/yaw/dive centered. After one second of fresh neutral
   input, press **Arm** while continuing to hold Space.
3. Hold Space and drag the circular pad. The top requests nose up, the bottom
   requests nose down, and left and right request port and starboard yaw.
   The pad combines pitch and yaw within a unit disk and springs to neutral on
   release or capture loss. R/F request nose down/up and A/D request port/starboard.
   The throttle slider to the right requests ahead at the top, neutral in the
   center, and reverse at the bottom. W/S request ahead/reverse. Keyboard effort is 50%.
   Pad dragging does not enable input or arm the vehicle. The **Buoyancy** control
   is a three-position vertical selector: Positive at the top, Neutral in the
   middle and Negative at the bottom. Neutral is selected initially and after
   input release. These are
   high-level effort/target commands, never actuator outputs.
4. Releasing Space, losing window focus or disconnecting
   clears local input. Without fresh movement the peer enters command-loss failsafe.
5. Restore held neutral input, press **Clear failsafe**, complete qualification again,
   then explicitly arm. Resumed communication alone never resumes control.

There is no on-screen input-enable button. Space remains the hold-to-enable
control, including while clicking Arm or Clear failsafe. The input snapshot expires
after 200 ms if the UI stops refreshing it, independently of the background
communication loop. Open **Controls** in the dashboard header for the keyboard
and gamepad reference. Opening it releases held input.

### Keyboard and on-screen controls

| Action | Control |
| --- | --- |
| Hold to enable input | Space |
| Pitch nose up / down | F / R, or drag the trackpad up / down |
| Yaw port / starboard | A / D, or drag the trackpad left / right |
| Throttle ahead / reverse | W / S, or move the throttle slider up / down |
| Arm, clear failsafe, disarm, emergency stop | Corresponding dashboard buttons |
| Positive, neutral or negative buoyancy | Top, center or bottom of the buoyancy slider |
| Clear emergency latch | Use the dashboard button once the PC owns control and the emergency procedure has ended |

Simulation controls inject movement loss, the 5 m depth condition and depth-sensor
loss. **Local emergency reset** represents an action at the simulated vehicle and
is available in the simulation panel. The dashboard latch-clear button sends a
BCP request to the connected vehicle. The model
preserves emergency state across link reconnects and model reboots during the app
session. It has no durable emergency-latch storage across application restarts.

## Dashboard layout and depth indicator

Use the **Theme** picker beside the connection controls to switch between
**Modern**, **Green CRT**, **Amber CRT**, **Blue CRT**, **Deep Sea**,
**Dusk** and **Pixel Art**. Deep Sea uses teal accents and Dusk uses lavender accents. The CRT
themes use system monospace text, square panels, and a pixelated attitude
display with scanlines. The app restores your selected theme on startup and
defaults to **Modern**. Each theme has its own [submarine icon](theme-icons.png)
beside the BAJOLS wordmark. The icon follows the theme and does not indicate
vehicle status.

[Pixel Art preview](pixel-art.png) shows the simulator with a navy grid,
amber hull, mint controls and an original submarine insignia. The pixel
renderer uses the same live heading, pitch, roll and sonar projection as
the other themes. It keeps the display in full color without CRT scanlines.

Telemetry and vehicle status overlay the 3D scene. Battery readings appear
on the left, and water temperature and propulsion RPM on the right. The heading
readout sits below-left: a prominent 16-point compass direction (including NNW),
with smaller degrees and simulation/estimate provenance underneath. Pitch remains
below the view. When magnetic heading is missing or stale, the readout shows
**YAW** if relative yaw is fresh. Otherwise it shows a dash.

The depth gauge is to the right of the submarine, with surface at 0 m and the
bottom of the display scale at 4.5 m. A marker shows current depth, with a small
colour-matched depth readout alongside it. Both warm from teal through amber to
red approaching 4.5 m; the marker clamps at the bottom for deeper readings while
the text continues to report actual depth. Invalid, stale or disconnected depth
hides the marker and shows a dash. This gauge does not change onboard depth policy.

The full-width control panel sits below the scene. The circular pitch/yaw pad
and vertical throttle slider share an outlined box centred in the panel. The throttle
label is beside the neutral notch, with ahead and reverse percentages near the ends.
Buoyancy sits immediately to the right, in an outlined box of matching height.
Arm, Disarm, Clear failsafe and Emergency stop share a box anchored at the bottom.
The default and minimum window layouts are checked without scrollbars.

## Visual attitude

The 3D model needs fresh pitch and a yaw reference. Positive pitch raises
the bow. Positive roll lowers starboard. If roll is unavailable, the model
uses zero roll and the label says **Roll unavailable**.

| Fresh readings | What the model shows |
| --- | --- |
| Pitch and magnetic heading | Compass orientation, with north into the screen and east to the right |
| Pitch and only relative yaw | **RELATIVE YAW · STARTUP REFERENCE**. The gyro reference can drift or restart. |
| Missing pitch or both yaw sources unavailable | **ATTITUDE UNAVAILABLE · STATIC MODEL** |

Turns follow the shortest path across zero degrees. The pose comes from
telemetry. Control input alone cannot change it.

In the simulator, yaw changes heading only
while thrust is applied, with turn rate proportional to thrust magnitude. Dive
effort approaches a pitch angle, forward effort and pitch affect depth, and buoyancy
actions add illustrative ascent/descent. Hold Space, arm, then use W/S, A/D and R/F
to see the response. These rates are visual fixtures, not physical calibration.

## Status and command behavior

The left overlay uses plain-language safety states, selected control source,
buoyancy activity/estimate, arming requirements, restrictions and historical action
and fault reports. For example, command expiry is shown as **Stopped · input lost**.
Unknown or stale status stays **Status unconfirmed**; no missing report means safe.

The **Neutral input check** is a progress bar and percentage for the onboard
one-second qualification. It measures fresh centred forward/yaw/dive input, not
neutral buoyancy. It resets when qualification breaks, and is hidden while armed.
Waiting for fresh control input means the selected source is not supplying current
movement commands, even if the communications link is healthy. A completed bar is
not permission by itself: other blockers, the local input hold and an explicit
Arm action still apply. Unconfirmed status shows an unavailable check with zero
progress. Fault and action reports are historical, not evidence of current state.


- Connection, session and status freshness are distinct. Missing or stale status is
  UNKNOWN/unconfirmed, never inferred disarmed. Status expires after one second.
- Telemetry checks validity, quality flags, sample age and local elapsed time. Missing,
  invalid or old measurements display a dash. Simulated/estimated values are labeled.
- Arm requires confirmed compatible capabilities, ownership, a fresh ticket, fresh
  enabled operator input and zero onboard arming blockers.
- Disarm and emergency stop remain available to an established configured session
  even if status/tickets are stale. A lost physical connection cannot deliver them.
- Request results show onboard acceptance/rejection; sending a request is not proof
  that a physical action completed. There are no automatic command retries.
- A wrong vehicle ID, unsupported status or mismatched capabilities cannot authorize
  movement. Changed capabilities within a session terminate the connection.

## YAML configuration

Use **Load YAML…** while disconnected to select a `.yaml` or `.yml` file.
The app validates the file before applying it and shows the active filename in
the status banner. If validation fails, the banner displays the error and the
previous configuration stays active. To switch files during a session, press
**Disconnect** first. For simulator use, save a local copy of the
[example simulator YAML](Bajols.GroundStation/station.yaml).

The app remembers your last successfully loaded YAML file and reloads it on
startup. Press **Connect** to start a session. If the file was moved or no longer
validates, select a replacement with **Load YAML…**.

You can override the remembered file at startup with `--config`. A successful
load becomes the new remembered file. For a source checkout,
run the following from `groundstation/`. For an installed Linux build, run
`bajols-groundstation --config /path/to/station.yaml`.

```sh
dotnet run --project Bajols.GroundStation -- --config /path/to/station.yaml
```

Schema 1 selects `transport: simulator` or `transport: serial`. Serial requires
the actual provisioned 32-hex-character vehicle ID; the simulator ID cannot be
used for serial. Select the vehicle's port from the top-bar dropdown: Linux lists only
`/dev/ttyUSB*` and `/dev/ttyACM*`, and Windows lists `COM*`. The legacy YAML
`port` field is ignored. Baud is fixed at the BCP v1 115200/8N1 profile. This
adapter requires BCP firmware/another BCP
peer. The default vehicle build now integrates BCP without actuator
support; it requires verified writable startup before establishing a session.
See [vehicle integration](../firmware/vehicle/README.md) and
[the Mega/ESP32 build and provisioning guide](../firmware/BUILD_AND_PROVISION.md).
Its default unavailable instrument reports are not live sensor readings; an
optional firmware demo explicitly marks synthetic readings. Missing movement
capabilities keep Arm unavailable even when the serial link is confirmed.

Unknown/duplicate YAML keys, oversized files, unsupported schemas, missing/invalid
identity, nonfinite input settings and out-of-range timeouts/buffers are rejected.
If a replacement file fails validation, the station keeps the previous
configuration. Without a valid configuration, Connect stays disabled. Correct
the file and select **Load YAML…** again while disconnected.
Desktop configuration does not override onboard safety thresholds or the depth limit.

The optional `depth_gauge_maximum_metres` setting controls the visual scale in
the 3D vehicle view. It accepts values from 0.5 to 100 metres and defaults to
4.5 metres. For example, `flatsub.yaml` uses 10 metres. This display setting
does not change onboard depth limits.

## Project boundaries

C# style: use one statement per line and braces for every conditional body.
Document every type, record, field, property, event, enum member, method and
constructor, including private helpers and tests, with XML summaries. Give grouped
fields separate declarations and summaries. Document positional record properties
and primary constructors with parameter descriptions; document local functions
with explanatory comments. The ground-station `.editorconfig` records formatting
preferences. The build enforces braces and emits XML documentation, treating missing
public API documentation as an error.

| Project | Responsibility |
|---|---|
| Bajols.Protocol | Transport-independent messages, CRC/COBS codec and bounded decoder; no other project/package dependencies |
| Bajols.Core | Domain connection state and normalized movement intent |
| Bajols.Communication | Client session/authorization, bounded serial and simulator wire transports |
| Bajols.Input | Fresh input snapshots, hold gating, normalization and expiry |
| Bajols.Configuration | Strict human-editable YAML schema and validation |
| Bajols.Simulator | Deterministic reference peer/safety state model, independent of Avalonia and serial APIs |
| Bajols.GroundStation | Avalonia views, observable view model and explicit operator commands |

The simulator and ground station communicate through encoded BCP frames; neither
gets a codec bypass for command handling. Simulator queues hold at most 16 whole
frames in each direction. Its outbound congestion policy drops frames rather than
building a backlog. Serial reads use a caller buffer capped to 256-byte chunks;
writes allow at most one 116-byte frame. Driver operations use finite timeouts off
the UI thread; cancellation closes the serial connection. Actual driver open/close
latency remains OS/device-dependent and requires hardware testing.

## Gamepad

The ground station uses the first SDL2-mapped game controller. On Debian or
Ubuntu, install `libsdl2-2.0-0` if needed. The Windows installer includes the
x64 `SDL2.dll`; manually assembled Windows builds need the matching SDL2 runtime
beside the executable. Connect the
controller by USB or Bluetooth and keep the ground-station window focused.

While disconnected from the vehicle, select **Calibrate gamepad…**. Release both
sticks and select **Measure center**. Then move the right stick fully in each
cardinal direction and the left stick fully up and down. Select
**Save calibration**. The station remembers the profile for the SDL controller
model. Measured stick endpoints map to full input, and the measured resting
range plus a drift margin maps to zero. Repeat calibration if you saved a
profile with the previous stick assignments.

| Control | Action |
| --- | --- |
| Left stick up/down | Ahead/reverse throttle. |
| Left stick click | Lock the current throttle effort while armed and holding left shoulder. Click again to return throttle to the stick. |
| X / B (west / east face buttons) | Trim locked throttle toward reverse / ahead by two percentage points per press. |
| Right stick | Trackpad pitch and yaw. Up requests nose up, and left/right turn port/starboard. |
| Left shoulder | Hold to enable input. Center both sticks for neutral qualification. |
| Right trigger | Arm once the normal arming checks pass. |
| Right shoulder | Clear failsafe when the normal checks allow it. |
| Left trigger | Disarm. |
| A (south face button) | Emergency stop. |
| Y (north face button) | Clear the emergency latch once the PC owns control and the emergency procedure has ended. |
| D-pad up/down | Select positive/negative buoyancy while holding left shoulder. |
| D-pad left/right | Select neutral buoyancy while holding left shoulder. |

Releasing left shoulder, unplugging the controller, or losing window focus
clears gamepad movement and buoyancy. Press left shoulder again to resume
sampling. Throttle lock holds commanded effort and leaves pitch and yaw under
stick control. The throttle display shows **LOCKED** while active. Releasing left
shoulder, disconnecting, losing focus, disarming, or entering failsafe cancels
the lock. Disarm, emergency stop, and emergency latch clear are available with
left shoulder released. The vehicle still determines which actions are available.

## Simulator limitations and next hardware work

The simulated vehicle models authorization, tickets, replay/idempotency, safety
latches and illustrative motion, not hydrodynamics. Depth can also be overridden by
fault injection, buoyancy estimate stays unknown, and evacuation completion is simulated. Its 4.5 m
intervention / 4 m release profile is a test fixture, not approved hardware calibration.

Onboard firmware still owns real actuator control and safety. Persistent boot/latch
storage, ballast hardware, sensors, profile validation and powered testing remain
separate work. Simulated behavior and driver-loopback tests do not validate them.

## Simulated objects

In the attitude panel, set range (0–6 m) and bearing, then choose **Place object**
to add a stationary world point relative to the vehicle's current pose. Movement
changes its reported relative position. **Clear objects** removes all points.
At most 32 points can be placed; the synthetic sensor reports the nearest four in
a six-metre forward hemisphere, marking truncation. The optional **Body-relative test
return** checkbox injects a return that follows the vehicle for display testing.

Object acquisitions travel through encoded BCP object reports and the client's
session/freshness checks. Expired acquisitions are marked stale; heartbeats cannot
make them current. Fresh markers flash and become more prominent closer to the
sensor. The [Mega bench sonar](../protocol/BCP_OBJECT_REPORTING_PROPOSAL.md#mega-bench-source)
also uses this display. Its forward bearing is estimated. The view does not
measure hull clearance, render uncertainty or trigger avoidance.

The object display retains the latest source snapshot within six metres when its
acquisition expires. Historical markers stop flashing and fade to grey/white over
one second after expiry, with a stale label. Their positions are last reported
body-relative positions, not motion-compensated tracks. New source snapshots
replace them (including empty/fault snapshots); disconnect clears them. This is a
presentation change and does not renew freshness or change the BCP wire layout.

The six-metre display/simulator limit provisionally covers the anticipated 3–6 m
sensor class. It is not a validated physical detection range or selected hardware
specification. BCP ranges remain unsigned millimetres; no wire change is needed.

The dashed ray from the bow is a **one-metre reference**, not the sensor range or
field of view. Object spacing uses 3.4 schematic model units per metre, with
perspective projection and edge clamping. This enlarged visual scale is independent
of the six-metre reporting/display limit and distance-based warning prominence.
Distant markers can reach the view edge; their labels retain reported distance.
Neither the model dimensions nor marker spacing establish calibrated hull clearance.
