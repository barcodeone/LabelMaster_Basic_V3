================================================================================
LabelMaster - User Guide & Quick Start Manual
================================================================================

Developer: ENDREAM Inc.
Support Email: endreaminc@gmail.com
Software Download: https://xpix.co.kr/labelmaster/windows/download
Version: v1.3.5

--------------------------------------------------------------------------------
1. Software License & Intellectual Property Policy
--------------------------------------------------------------------------------
- All copyrights and intellectual property rights to this software belong to
  ENDREAM Inc.
- Core LabelMaster features are free to use. Optional PRO Add-on Studios are
  exclusively available in the Microsoft Store edition via in-app purchase.
- Decompiling, reverse engineering, unauthorized modification, binary tampering,
  or commercial redistribution without prior written consent is strictly
  prohibited.

--------------------------------------------------------------------------------
2. Quick Start Guide
--------------------------------------------------------------------------------
[Printer Setup]
  - USB / LAN: Install your TSPL label printer's official Windows driver.
  - Bluetooth: You can discover and pair Bluetooth TSPL printers directly
    under [Printer Settings > Bluetooth] even without a vendor driver.

[Step 1] Click [New Label] on the Home Dashboard to set label dimensions (mm),
         multi-column layout, sensor type (GAP / BLINE / CONTINUOUS), and print
         method (Direct Thermal / Thermal Transfer Ribbon).
[Step 2] Design freely on the canvas (Text, Barcodes/QR, Images, PDF pages,
         Tables, Serial, DateTime), or drag and drop an Excel (.xlsx) file to
         map columns. (Use [Data > Download Sample Excel...] for a sample.)
[Step 3] Click [Print] or use Excel batch printing buttons for high-speed output.

--------------------------------------------------------------------------------
3. Frequently Asked Questions (FAQ) & Tips
--------------------------------------------------------------------------------
Q. My printer does not appear in the printer list.
A. For USB/LAN, verify the Windows driver installation and click Refresh.
   For Bluetooth, open [Printer Settings > Bluetooth > Scan Nearby Devices].

Q. Labels shift or drift off position when printing.
A. Open [Printer Settings] > [Paper Sensing (Auto Gap Calibration)] so the
   printer automatically calibrates label gaps or black marks.

Q. Barcodes look faint or do not scan cleanly.
A. Open [Printer Settings] and increase Print Density (Darkness) to 10-12.

Q. How do I unlink an Excel file and return to manual input?
A. Click [Data > Unlink Excel] or click the unlink button in the element source
   inspector panel.

Q. How do I preserve my settings when updating to a newer version?
A. - Setup Installer / Microsoft Store: Your settings are preserved automatically.
   - Portable ZIP: Copy 'Info/app_settings.json' from your existing folder into
     the new folder's 'Info' directory (or overwrite LabelMaster.exe directly).

--------------------------------------------------------------------------------
4. Support & Compatibility
--------------------------------------------------------------------------------
- Developer: ENDREAM Inc.
- Support: endreaminc@gmail.com
- Download: https://xpix.co.kr/labelmaster/windows/download
- Supported OS: Windows 10, Windows 11 (32/64-bit)
- Supported Printers: All TSPL / TSPL-EZ compatible thermal & thermal-transfer
  label printers (USB, LAN, Bluetooth / Driverless SPP)

Copyright (c) 2026 ENDREAM Inc. All rights reserved.
================================================================================
