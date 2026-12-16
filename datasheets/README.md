# Hardware datasheets

Offline references for the hardware named in the BAJOLS build, wiring and
bench documentation. Board guides, schematics and drawings are labeled by
document type. For generic breakout boards, the IC datasheet covers the chip.
Use the actual breakout revision to identify its supply, pinout and fitted components.

For installed settings, see the [Mega sensor map](../Documentation/Sensor_notes/README.md),
[actuator assignments](../Documentation/Wiring/MEGA_ACTUATORS.md) and
[radio and tether wiring](../Documentation/Wiring/RF_BUOY_TETHER.md).
For mechanical fit, see the [printable trays](../hardware/electronics-frame/README.md).

| Hardware | Local PDF | Source |
| --- | --- | --- |
| Arduino Mega 2560 Rev3 | [Board datasheet](arduino-mega-2560-rev3.pdf) | [Arduino](https://docs.arduino.cc/resources/datasheets/A000067-datasheet.pdf) |
| ATmega2560 | [Microcontroller datasheet](atmega2560.pdf) | [Atmel document hosted by Microchip](https://ww1.microchip.com/downloads/en/devicedoc/atmel-2549-8-bit-avr-microcontroller-atmega640-1280-1281-2560-2561_datasheet.pdf) |
| ESP32-WROOM-32 | [Module datasheet](esp32-wroom-32.pdf) | [Espressif](https://www.espressif.com/sites/default/files/documentation/esp32-wroom-32_datasheet_en.pdf) |
| ESP32-DevKitC V4 | [Carrier board schematic](esp32-devkitc-v4-schematic.pdf) | [Espressif](https://dl.espressif.com/dl/schematics/esp32_devkitc_v4-sch.pdf) |
| Adafruit RFM69HCW breakout | [Breakout guide](adafruit-rfm-breakouts-guide.pdf) · [HopeRF radio module datasheet](rfm69hcw.pdf) | [Adafruit guide](https://learn.adafruit.com/adafruit-rfm69hcw-and-rfm96-rfm95-rfm98-lora-packet-padio-breakouts.pdf) · [Adafruit-hosted HopeRF datasheet](https://cdn-shop.adafruit.com/product-files/3076/RFM69HCW-V1.1.pdf) |
| JESSINIE TTL-to-RS-422 module example | [MAX490 transceiver IC datasheet](max490.pdf) | [Module listing](https://www.amazon.com/dp/B0C1C3VHZW) · [Analog Devices document mirrored by LCSC](https://atta.szlcsc.com/upload/public/pdf/source/20231009/8F660CD7A2C2DC361566D60FABF52BCD.pdf) |
| Waveshare TTL TO RS422 (B) | [Module manual](waveshare-ttl-to-rs422-b-manual.pdf) | [Waveshare wiki](https://www.waveshare.com/wiki/TTL_TO_RS422_%28B%29) · [PDF mirror](https://m.media-amazon.com/images/I/A1U8YanKzpL.pdf) |
| INA219 battery monitor | [Monitor IC datasheet](ina219.pdf) | [TI](https://www.ti.com/lit/ds/symlink/ina219.pdf) |
| INA228 battery monitor | [Monitor IC datasheet](ina228.pdf) | [TI](https://www.ti.com/lit/ds/symlink/ina228.pdf) |
| PCA9685 PWM shield | [PWM controller datasheet](pca9685.pdf) | [NXP](https://www.nxp.com/docs/en/data-sheet/PCA9685.pdf) |
| L298N motor driver module | [L298 family datasheet](l298.pdf) | [STMicroelectronics](https://www.st.com/resource/en/datasheet/l298.pdf) |
| GY-9250 attitude breakout | [MPU-9250 product specification](mpu-9250.pdf) · [MPU-6500 product specification](mpu-6500.pdf) · [AK8963 magnetometer datasheet](ak8963.pdf) | [SparkFun TDK mirror](https://cdn.sparkfun.com/assets/2/b/f/4/d/PS-MPU-9250A-01-v1.1.pdf) · [SnapEDA TDK mirror](https://s3.amazonaws.com/snapeda/datasheet/MPU-6500_TDK_InvenSense.pdf) · [DigiKey AKM mirror](https://mm.digikey.com/Volume0/opasdata/d220001/medias/docus/4444/AK8963.pdf) |

## Water sensor and cameras

| Hardware | Local PDF | Source |
| --- | --- | --- |
| GY-MS5837-30BA | [TE MS5837-30BA sensor datasheet](ms5837-30ba.pdf) | [TE product page](https://www.te.com/en/product-CAT-BLPS0017.html) · [Blue Robotics forum PDF mirror](https://discuss.bluerobotics.com/uploads/short-url/m8bADFTsQQTkJml6GdMJyKCBkT7.pdf) |
| Adafruit #397 | [TTL Serial Camera guide](adafruit-ttl-serial-camera.pdf) · [VC0706 UART commands](vc0706-protocol.pdf) | [Adafruit guide](https://learn.adafruit.com/ttl-serial-camera.pdf) · [Adafruit-hosted protocol](https://cdn-shop.adafruit.com/datasheets/VC0706protocol.pdf) |
| ArduCAM Mini 2MP Plus (B0067) | [OV2640 module pinout and dimensions, rev. 2.1](arducam-b0067.pdf) | [ArduCAM module](https://www.arducam.com/arducam-2mp-spi-camera-b0067-arduino.html) · [UCTRONICS PDF](https://www.uctronics.com/download/B0067.pdf) |

- **MS5837-30BA** — See pages 7–8 for compensation, page 9 for D2
  commands and page 12 for CRC-4. The sensor datasheet does not establish
  the GY board’s regulator or level shifting. Check the
  [breakout wiring notes](../Documentation/Sensor_notes/README.md#depth-and-pressure).
- **Cameras** — See page 11 of the Adafruit guide for its voltage divider
  and pages 7–9 of the protocol for frame-buffer commands. The vendor
  examples use different boards. Follow the [Mega camera pin tables](../Documentation/DIVE_CAMERA.md#connect-one-vehicle-camera)
  for Serial2 or SPI and I²C.

## FlatSub wiring drawing

Additional hardware identified in the [FlatSub wiring drawing](../Documentation/Wiring/FlatSub-Wiring_bb.png).
The Mega, L298N and servo references are listed above.

| Hardware | Local PDF | Source |
| --- | --- | --- |
| Adafruit PCA9685 breakout | [Board guide](adafruit-pca9685-breakout-guide.pdf) | [Adafruit](https://learn.adafruit.com/16-channel-pwm-servo-driver.pdf) |
| LM2596 adjustable buck converter | [Regulator IC datasheet](lm2596.pdf) | [TI](https://www.ti.com/lit/ds/symlink/lm2596.pdf) |

## Modules without a verified PDF

- **DFRobot SEN0599 sonar.** DFRobot publishes the specifications, pinout
  and UART reference on its [SEN0599 wiki](https://wiki.dfrobot.com/sen0599/).
- **XGZP040 analog alternative.** The firmware documentation gives the module
  marking and pressure range. The exact sensor and amplifier revision are
  unconfirmed. See the [module listing](https://domoticx.net/webshop/lucht-waterdruk-sensor-tot-04-bar-40-kpa-6-psi-module-xgzp040/).
- **D-1458 power distribution block.** The [electronics frame guide](../hardware/electronics-frame/README.md)
  records its mounting dimensions. The drawing referenced there is absent
  from the repository.
- **Ballast pump.** The FlatSub wiring drawing gives no model number.
