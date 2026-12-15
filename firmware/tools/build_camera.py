"""Compile the Mega camera bench profile without installing ArduCAM globally."""

import argparse
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from zipfile import ZipFile

FIRMWARE = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--serial1", action="store_true", help="use the tether and omit USB calibration")
    parser.add_argument("--flags", type=Path, default=FIRMWARE / "mega-bench.flags",
                        help="local USB bench flags with the provisioned EEPROM base")
    parser.add_argument("--output", type=Path, required=True, help="Arduino CLI output directory")
    args = parser.parse_args()
    flags = args.flags.read_text().split()
    if args.serial1:
        flags = [flag for flag in flags if flag != "-DBAJOLS_MPU_USB_CALIBRATION"]
        flags.append("-DBAJOLS_BCP_USE_SERIAL1")
    flags.append("-DBAJOLS_CAMERA_CS=53")

    with TemporaryDirectory() as libraries:
        with ZipFile(FIRMWARE / "vendor/ArduCAM-OV2640.zip") as archive:
            archive.extractall(libraries)
        subprocess.run([
            "arduino-cli", "compile", "--fqbn", "arduino:avr:mega",
            "--build-path", Path(libraries) / "build",
            "--libraries", FIRMWARE / "Libraries", "--library", Path(libraries) / "ArduCAM",
            "--build-property", "compiler.cpp.extra_flags=" + " ".join(flags),
            "--output-dir", args.output, FIRMWARE / "vehicle",
        ], check=True)


if __name__ == "__main__":
    main()
