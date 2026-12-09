================================================================================
LabelMaster - User Guide & Quick Start Manual
================================================================================

Developer: ENDREAM Inc.
Support Email: endreaminc@gmail.com
Software Download: https://xpix.co.kr/labelmaster/windows/download
Version: v2.0.0

--------------------------------------------------------------------------------
1. Software License & Intellectual Property Policy
--------------------------------------------------------------------------------
- All copyrights and intellectual property rights to this software belong to
  ENDREAM Inc.
- This software is provided under ENDREAM Inc.'s service policy; certain
  features or add-ons may require a paid license or be updated per policy.
- Decompiling, reverse engineering, unauthorized modification, binary tampering,
  or commercial redistribution without prior written consent is strictly
  prohibited.

--------------------------------------------------------------------------------
2. Quick Start Guide (Read Before First Use)
--------------------------------------------------------------------------------
[Prerequisite] Install the official Windows printer driver for your TSPL label
               printer first so Windows recognizes the device.

[Step 1] Set the label paper size (Width x Height in mm) using the New Label
         Wizard or top dimension bar.
[Step 2] Drag and drop an Excel file (.xlsx) onto the workspace and map columns
         to label elements.
[Step 3] Click [Print Label] or [Batch Print All Excel] to print at high speed.

--------------------------------------------------------------------------------
3. Frequently Asked Questions (FAQ) & Tips
--------------------------------------------------------------------------------
Q. My printer does not appear in the printer list.
A. Verify that the Windows printer driver is installed and the USB/LAN/Bluetooth
   connection is active, then click the Refresh button.

Q. Labels shift or drift off position when printing.
A. Open [Printer Settings] > [Paper Sensing (Auto Gap Calibration)] so the
   printer automatically detects the label gap/black mark.

Q. Barcodes look faint or do not scan cleanly.
A. Open [Printer Settings] and increase Print Density (Darkness) to 10-12.

Q. My Excel file will not open.
A. Make sure the file is not open/locked in Microsoft Excel, or re-save it as
   "Excel Workbook (*.xlsx)".

Q. How do I preserve my settings when updating to a newer version?
A. Copy 'Info/app_settings.json' from your existing LabelMaster folder into the
   new version's 'Info' folder.

--------------------------------------------------------------------------------
4. Support & Compatibility
--------------------------------------------------------------------------------
- Developer: ENDREAM Inc.
- Support: endreaminc@gmail.com
- Supported OS: Windows 10, Windows 11 (32/64-bit)
- Supported Printers: All TSPL / TSPL-EZ compatible thermal label printers

Copyright (c) 2026 ENDREAM Inc. All rights reserved.
================================================================================
