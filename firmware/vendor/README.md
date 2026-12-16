# ArduCAM source archive

[ArduCAM-OV2640.zip](ArduCAM-OV2640.zip) contains the top-level files of
[ArduCAM/Arduino at 066a7ea](https://github.com/ArduCAM/Arduino/tree/066a7ea1ccae4813e9a9b9d04e55f96bb8b4039e/ArduCAM).
The example folder is omitted. In `memorysaver.h`, the enabled platform
changes from `OV5642_MINI_5MP_PLUS` to `OV2640_MINI_2MP_PLUS`.
The archive retains the library's LGPL 2.1 text as `LICENSE.txt` and the
repository's MIT notice as `LICENSE-repository`. See `BAJOLS.txt` inside
the ZIP for the revision and configuration change.

The [camera build helper](../../Documentation/DIVE_CAMERA.md#build-the-camera-firmware)
extracts a temporary copy for ArduCAM builds. The Adafruit #397 build
(`--camera vc0706`) skips this archive. Neither requires a global camera library.
