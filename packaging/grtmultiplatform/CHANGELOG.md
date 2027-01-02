# GRTMultiPlatform changelog

Newest first.

## 1.1.90 (2027-01-02)
- Fixed: a ShotMarker .tar whose string keeps its shots as plain entries with no saved group now imports its shots and positions instead of saying "no shot with a position or velocity"; sighters among the rejected shots are marked as sighters too (reported by beaware3136).

## 1.1.89 (2027-01-02)

- Fixed: a .shotgroup file from Gordon's Reloading Tool whose sheet is written as <ShotGroup> opens instead of saying "no <shotgroup> in the file" (#66, reported by Fishnet).

## 1.1.88 (2027-01-02)

- Fixed: after a ShotMarker import of many strings, the tabs past the right edge of the Results tab row can be reached: a scroll bar shows below the row while tabs are hidden, as below the file tabs.
- Fixed: the note on an imported ShotMarker shot group shows all its lines (sighters, group size, velocities) instead of cutting off.

## 1.1.87 (2027-01-02)

- Added: Import ShotMarker .csv and .tar exports directly (Measurements ▸ import, or Add tab): each string you tick becomes a Measurements tab and a shot group tab with the target, impacts, scores and ShotMarker's statistics (requested by beaware3136).
- Changed: the ShotMarker import plugin is no longer bundled; its import is built in.

## 1.1.86 (2027-01-02)

- Added: the Barrel round count and Tuner setting fields can be renamed (right-click the name), and each can show a result in the Results text computed from another Cartridge length, e.g. a touch CBTO minus CBTO (Charlie's design, requested by beaware3136).

## 1.1.85 (2027-01-02)

- Changed: **Help ▸ Internal ballistics models**: "reloader" is now "hand-loader" in the model check (BNP1's wording).

## 1.1.84 (2027-01-02)

- Fixed: **Measurements**: a load saved by Gordon's Reloading Tool now shows each charge's summary (avg, SD, ES, min, max, delta) the way Gordon's did. GMP took an attribute Gordon's does not use for this as "summary off", so many older files opened with the summary hidden. Show Summary is now read from and saved where Gordon's keeps it. A charge you set to "shots only" in an earlier GMP may show its summary again; one click on its button hides it (#62, reported by beaware3136).
- Fixed: **Import a LabRadar file** reads the series files of newer LabRadar LX firmware (';'-separated, "Shot ID", columns V0 and V10.00 with no unit row). Before, nothing was imported (#63, reported by beaware3136).

## 1.1.83 (2027-01-02)

- Changed: **Help ▸ Internal ballistics models**: the check against 556 published loads now gives the numbers for loads that fill the case and burn all the powder separately from the rest. On those, Kolbe's model comes closer than Gordon's. The old wording, "about 13% too low with Kolbe's model", was an average that hid this. Wording agreed with Geoffrey Kolbe.

## 1.1.82 (2027-01-02)

- Added: **Print Preview** has a **Margins** button: set the left, right, top and bottom margins of printed reports, help pages and PDFs (5–60 mm, in inches on Letter paper; about 2 cm by default). **Save as PDF** in the report window uses them too, and GMP remembers them. Asked by Scotty-B.

## 1.1.81 (2027-01-02)

- Fixed: in **Extras ▸ Parametric powder search ▸ Via shot development**, the **Powders to develop** list showed only one row under the targets, and the window could not be made bigger. The window now opens taller, the list always shows at least four rows, and you can drag the window bigger to see more (#60, reported by Bk32).

## 1.1.80 (2027-01-01)

- Added: in the **Report Designer**, **Tabs marked Show in report** has a second tick, **Start each tab on a new page**. When the report is printed or saved as a PDF, every tab after the first then begins on its own page; the report on screen does not change, and a design without the tick is saved as before. Asked by Charlie.
- Changed: the **Report Designer** no longer offers **Pictures marked Show in report** in the list of values to add, as **Tabs marked Show in report** prints those pictures already and using both printed them twice. A design that already has it prints as before, and you can remove it there. Asked by Charlie.
- Fixed: a picture tab ticked Show in report that holds no picture (only other files, such as a .csv) printed its title on its own. It now prints nothing. Asked by Charlie.

## 1.1.79 (2027-01-01)

- Added: **True the BC…** in the **Ballistic calculator** finds the BC that matches what you measured, from speeds at two or more distances (radar, or chronographs at two distances) or from drops past the zero range (MOA, mil, inches or cm), in G1 or G7, using the calculator's rifle, air and wind. With more points than needed it fits all of them and shows the average miss. **Keep in load** keeps the trued BC in the load, marked as trued with its method and date; the database BC and the load's own G1 and G7 BC are never changed. The calculator then uses the trued BC and says so, and **Use database BC** goes back. You can also add a copy of the bullet with the trued BC to your own projectiles. A BC trued from drops also takes up any error in the muzzle velocity, zero and scope clicks, so true the muzzle velocity at a middle distance first; the help page explains how. Loads without a trued BC show the same table as before. Suggested by Scotty-B (#58).
- Fixed: in a printed or PDF report at a large **Text size**, a picture with a set width (the cartridge drawing, the powder chart) could run past the right margin and be cut off. A picture wider than the page now shrinks to fit, keeping its shape; the report on screen does not change (#59, reported by Scotty-B).

## 1.1.78 (2027-01-01)

- Added: in the **Report Designer**, a single value can now start a new printed page too: select it in the section's list and tick **Start on a new page**. When the report is printed or saved as a PDF, the values before it end that page and the rest of the section carries on at the top of the next one. The list shows the value with "· Start on a new page" after it; the report on screen does not change, and a design without such ticks is saved as before. Suggested by Scotty-B (#57).
- Changed: a printed or PDF report page no longer ends right after a heading. The heading goes over to the next page with at least the first two lines under it, so a heading is not left alone at the bottom of a page. Suggested by Scotty-B (#57).

## 1.1.77 (2027-01-01)

- Changed: on the **Results** tab, maximum pressure and muzzle velocity now appear only once, in the large line above the lists. The standard list no longer repeats them in small type (Add still offers both), which gives a little more room. Each large value has its own unit ruler: move the mouse over it and click the ruler to switch the unit. A saved or copied Results picture shows the large line when the lists leave those values out. If you changed your list yourself, it stays as it is. Asked for by Charlie.
- Fixed: **Import Caldwell readings** found no measurements in the .csv the current Caldwell app exports (one header row naming the columns: String Name, Shot Number, Velocity (FPS), Velocity (MPS), Exclude Shot, …, as from a VelociRadar). GMP now reads it: one series per string, named as in the app, shots in shot order, velocities from the m/s column (else ft/s), and a shot marked Exclude Shot is kept but left out of the summary. The note shows the file, firearm and device; each shot's note its time. Older Caldwell files read as before. Reported by kg (#50).

## 1.1.76 (2027-01-01)

- Added: more units to pick with the small ruler beside a value. **Heat of explosion (Qex)** can show in J/g as well as kJ/kg (1 J/g is 1 kJ/kg, so the number stays the same). **Material density (Pc)** and **Bulk density (Pcd)** can show in g/cm³ and gr/in³ as well as kg/m³ and lb/ft³ (1 g/cm³ = 1000 kg/m³; 1 gr/in³ ≈ 3.9543 kg/m³), also in Powder Calibration's unit list. The **effective cross section (Aeff)** can show in cm² as well as mm² and in² (1 cm² = 100 mm²). This changes only how the values are shown and typed: load files still keep Qex in kJ/kg, Pc and Pcd in kg/m³ and Aeff in mm², as Gordon's Reloading Tool reads them, a value typed in g/cm³ or cm² is stored as exactly the number typed in kg/m³ or mm² would be, and results are unchanged. There is no J/gr, as it would mix metric and imperial units. Suggested by George (ZA).

## 1.1.75 (2027-01-01)

- Added: the macOS zips have an **Unblock GRTMultiPlatform.command** script. Open Terminal, drag the script onto it and press Return: it clears the download block from that GRTMultiPlatform folder only (no password, no other macOS setting), so you no longer type the xattr command. README.txt keeps the typed command as a fallback. Suggested by MarcoB.

## 1.1.74 (2027-01-01)

- Fixed: the unit of the **Combustion coefficient (Ba)** is now given. Ba is in 1/(s·at), where 1 at = 1 kgf/cm² = 0.980665 bar: not per bar, and not per standard atmosphere. Help (Propellant and charge, Calculation model) and Ba's Info text (all languages) say so; Kolbe's Ba uses the same unit. Results are unchanged. Reported by BNP1 (#53).

## 1.1.73 (2027-01-01)

- Changed: with a **Primer Impulse Jump** that runs, the ladder tabs under Results show the load ratio over the case volume the jump runs to, as Gordon's Reloading Tool does (Charlie's 30-30 LEVERevolution load: 85.8 / 88.4 / 90.8 % in place of 93.4 / 96.0 / 98.7 %). The Load ratio in the Results text stays as loaded; pressure, velocity and warnings are unchanged. Asked for by Charlie.
- Changed: while the jump runs, the Cartridge pane's **Effective case volume** adds the jump and is shown in red, and the Primer Impulse Jump label turns red with a tip that explains it (all languages). Asked for by Charlie.

## 1.1.72 (2026-12-31)

- Fixed: **File ▸ Open** and **Save as** remember the folder you last opened a load from or saved it to, also after closing every load and after a restart. Before, with no load open, they always started in GMP's own Loads folder. A load that is open still starts the dialog in its own folder, and if the remembered folder is gone, the Loads folder is used as before. Reported by MarcoB (#52).

## 1.1.71 (2026-12-31)

- Changed: GMP now runs on **.NET 10** (was .NET 8, whose support ended in November 2026); the zips carry .NET 10.0.16. Results are unchanged: every validation load gives the same numbers as 1.1.70. Reported by Heppie (#47).
- Changed: on a Mac, GMP now needs **macOS 12 (Monterey) or later**; macOS 11 (Big Sur) is no longer supported. Windows and Linux need nothing new.
- Changed: the bundled **ShotMarker import plugin** is 0.3.0, also on .NET 10. On Windows it now needs Microsoft's .NET 10 Runtime in place of .NET 8 (Windows offers the download the first time you start it). It also no longer deletes export files you renamed to keep them, and skips export entries over 64 MB.

## 1.1.70 (2026-12-31)

- Fixed: **Save as** could replace a file without asking. When you type a name without its ending, GMP adds it (.grtload, .gmpload, …), and if a file with that full name was already there it was overwritten silently. GMP now asks before replacing it (No saves nothing), and the file type chosen in the save window decides the ending, so a .gmpload stays a .gmpload.
- Fixed: **Import ▸ LabRadar** kept only the muzzle speed of LabRadar LX files with downrange columns such as V9.14 (metres); the downrange speeds are in the Measurements tab and statistics again. LX files saved with tabs between the columns import too.
- Fixed: **Import ▸ Garmin Xero** reads files that use ";" between columns and "." as the thousands point (such as "2.835,8").
- Fixed: **Paste** in a picture gallery refuses files that are too large, with the same message as Add and drop, instead of reading them.
- Fixed: closing a load's tab while its **Cartridge Designer** has unsaved changes now asks Save / Don't save / Cancel first (Cancel keeps the tab), and the designer closes with the tab.
- Fixed: quitting while a report page is being edited asks about the unsaved page text first.
- Help and texts: "Add to DB" is "Add to database" on the help pages; the Kolbe model's compare note says the Gordon's curve is **dashed**, as drawn (all languages); the GMP Web page says it opens QuickLOAD .dat files.
- Security: Microsoft.Data.Sqlite 10.0.16, with SQLite's published security fix.

## 1.1.69 (2026-12-31)

- Help: the pages on **Auto Fit**, the **OBT** tool, **Powder model analysis & calibration**, **Chrono vs. simulation** and the **ladder** now match the program. Auto Fit is found on page 1 next to **Find OBT & adjust the charge (self-calibrating)**, starts from the powder's original entry (Gordon's database, or the user database for your own powders), and fits Gordon's, Kolbe's or both (**Models to fit**, **Table and chart show**); button and window names are the ones the program shows (**Save a copy of the .grtload file with the calibrated values.**, **Save to user database**, **Save to Pictures/Files**, **Kolbe base**); the ladder is described as the row of boxes it is (charge and load ratio in each box, pressure and velocity when you point at one, an orange triangle near the maximum and a hazard sign at or over it). No change to the program itself.

## 1.1.68 (2026-12-31)

- Fixed: **Import ▸ LabRadar** reads a LabRadar LX series file written in another language, such as French ("Numéro du coup", "Vélocité (m/s)", "Heure"). The LX writes its headings in the language the device is set to, and GMP only knew the English ones, so the file was refused. The table is now found by its distance columns (V0, V25, …) and units, the series number by the file name (Series4.csv) when there is no English heading, and the shot tracks are read too. Reported by Salx (#48).
- Security: the zips now bundle .NET runtime 8.0.34 (was 8.0.33), and the bundled ShotMarker import plugin (0.2.3) uses Tmds.DBus.Protocol 0.21.3 (was 0.20.0), both for published security fixes. Nothing else changes. Reported by Heppie (#47).

## 1.1.67 (2026-12-30)

- Help: the **Questions and answers** list at the bottom of the Help start page (F1) now shows the same 18 questions and guides as the **Questions and answers** page, in the same order. It was missing four (portable mode after the first run, where GMP Web keeps your loads, GMP Web already open in another tab, and the short names such as V₀ and Pmax), so searching found more than the start page showed. A test keeps the two lists the same. Also in GMP Web. Reported by Charlie (#46).

## 1.1.66 (2026-12-30)

- Help: **Update GRTMultiPlatform to a newer version** no longer says not to unzip over the old folder. On Windows that is now the simplest way: close the program, unzip the new zip over the old folder and replace the files; your data is not in the zip, so the UserData folder, your loads and a copied database stay, in Local and Portable mode. On macOS, drag the new app onto the old one and choose Replace. Unzipping into a new folder still works, and the portable copy offer is unchanged. Pointed out by Charlie.

## 1.1.65 (2026-12-30)

- Help: new question in **Questions and answers**: **How do I switch to portable mode after the first run?** Close the program, make an empty UserData folder next to it, start it and choose **Copy** to bring your data over; how to go back to Local, and what happens with new versions. Asked for by Charlie.

## 1.1.64 (2026-12-29)

- Fixed: in a Measurements tab, the tooltips of a charge's buttons (shots and summary, collapse) open to the right of the button, so near the bottom of the window they no longer cover it and swallow the click. Reported by Charlie.

## 1.1.63 (2026-12-29)

- Help: **Result tabs** now explains the button left of a Measurements charge's name (shots and summary, shots only, summary only), so it is easy to find; the right-click menu has no Show shots / Show summary items. Asked for by Charlie.

## 1.1.62 (2026-12-29)

- New: in the **Measurements** tab, the table icon left of a charge's name is now a button that picks what the charge shows: **shots and summary** (the start), **shots only** or **summary only**. Each click goes to the next one, its icon shows which is on (the table, a shot mark or Σ), and its tip says what the next click shows. The two right-click items Show shots and Show summary are gone, as the button does both (Charlie)

## 1.1.61 (2026-12-28)

- New: on the results chart, the readout above the graph shows **v**, **p** and **e** in their curve's colour (velocity blue, pressure red, energy green, in each colour theme's own shades), so it is plain which number goes with which curve; t and x stay in the text colour. The **z1**, **z2** and **95 %** marker lines and their labels now have their own colours (orange, purple and yellow), so they stand apart from the gray Pmax line they often sit next to (FR-31, suggested by Scotty-B, decided by Charlie)
- New: in the **Measurements** tab, a LabRadar shot's open tracking points get a heading line, **Velocity | Distance | Time**, as their distance sits in the Pressure column and their time in the Note column. Other chronographs have no tracking points, so they never show it (suggested by Shainus)
- Fixed: a **Labradar LX** series file in its "sep=;" form (a "Shot ID" table with V0 and V9.15m columns, as in a multiple-series export) imported nothing ("No measurements found"). It is now read like the other LX files, in metres, and the seriesNShots.csv files beside it are left out (reported by Shainus)

## 1.1.60 (2026-12-28)

- New: in the **Report Designer**, a section can **Start on a new page**. Tick it and the section starts on a new page when the report is printed or saved as a PDF, for example one page per part in a binder. The report on screen does not change, and a design without the tick is saved as before (FR-32, suggested by Scotty-B)

## 1.1.59 (2026-12-28)

- Fixed: a **Labradar LX** series was shown in yards when its distances came out as whole yards (the LX's 9.14 m is 10 yd), though the file writes every distance in metres. An LX series is now shown in metres as written: the columns are V0, V9.14 and so on, and the track diagram's distances are in m. Files imported before keep their yards; import them again for metres (#40, reported by Shainus)

## 1.1.58 (2026-12-28)

- Fixed: coming back to a database window (from another Space on a Mac, or with Alt+Tab) jumped the list back to the last row you clicked or opened. The list now stays where you scrolled it; the arrow keys and clicks still bring the row into view (#38, reported by WZ)
- Fixed: on **Auto Fit**'s result page with a long caution, or on a small screen, the table of strings was drawn over the chart. The table now gives way first and scrolls, then the chart shrinks, so they never overlap (#39, reported by Zafix)

## 1.1.57 (2026-12-28)

- New: **Labradar File / Folder** now also reads the **Labradar LX** series files (Series9.csv and the like). Before, an LX file gave "No measurements found", as in Gordon's Reloading Tool. Each file becomes one series with its shots, speeds, date and time, and the Shot1.csv, Shot2.csv… files beside it add the track diagrams; the LX's 9.14 m column shows as V10 yard (reported by Shainus)

## 1.1.56 (2026-12-28)

- Fixed: after **Auto Fit**'s **Use this powder** you are back on the first page of the **Optimal Barrel Time (OBT)** window, with no hint where the node list is. A line there now says to enter the measured velocity and press **Find OBT & adjust the charge (self-calibrating)**, which opens the page with the **Node charge adjustment** list; the help says the same (reported by Rick Kruger)

## 1.1.55 (2026-12-27)

- New: the **Ballistic calculator** now shows which load it is for at the top: the load's name, cartridge, bullet, powder (lot) and charge (the ladder box's charge when opened on one). **Copy table** and **Export CSV** put the same line and the summary above the table, so tables and screenshots of several loads can be told apart (FR-28, suggested by Buck Silverado)

## 1.1.54 (2026-12-27)

- Fixed: with several **Shot Group** tabs in a load whose pictures are the same size, zooming or moving the picture on one tab zoomed and moved it on the others too. Each tab now keeps its own zoom and position (#34, reported by Scotty-B)

## 1.1.53 (2026-12-27)

- Fixed: with **Size of text and toolbar** below 100%, the **Projectile tail** assistant cut off its fourth tail picture (Boattail). The pictures now grow and shrink with the text size, so all four always fit (#33, reported by Scotty-B)

## 1.1.52 (2026-12-27)

- Fixed: on Linux the results chart's **Pmax −15%** and **Pmax −25%** labels could show a box instead of the minus sign. They (and the axis titles) now use a font that has every character (#29, reported by Bofhenator)
- Fixed: in **Shot Group**, with several groups on one picture, resizing one group's Summary box resized every group's box. Each group's box now has its own size; a file from Gordon's Reloading Tool still opens with its one size for all (#28, reported by Scotty-B)

## 1.1.51 (2026-12-27)

- Fixed: **Save as** can save a load as **.gmpload** as well as .grtload. The file type list now has one entry for each (on a Mac, the File format menu), and the load's own extension comes first (#26, reported by George (ZA))
- Fixed: opening the **Gun Database** from a load whose gun name is already saved, but with other values, asked "No exact match" and then refused the name when you added it. It now says which values differ (for example Barrel length) and offers **Update the saved gun**, which opens the gun's editor with the load's values and saves over it; Add to database and Choose from database… are still there (#27, reported by George (ZA))

## 1.1.50 (2026-12-26)

- New: two more dark colour themes in **View ▸ Appearance**: **macOS Modern** (the warm greys of a Mac with its blue accent) and **Winter is Coming** (deep winter navy with icy blue, green and violet). Pick one, press Apply; both colour the window, tabs and scroll bars. A preset of your own that already had one of these names keeps its colours as "Name (2)"

## 1.1.49 (2026-12-26)

- New: two more dark colour themes in **View ▸ Appearance**: **Tokyo Night** (deep navy with soft blue, violet and green) and **Dracula** (purple-grey with its pink, purple, cyan and green). Pick one, press Apply; both colour the window, tabs and scroll bars. A preset of your own that already had one of these names keeps its colours as "Name (2)"

## 1.1.48 (2026-12-26)

- Fixed: the **Gordon's Classic** colour theme now looks like Gordon's Reloading Tool: dark slate panels and lists, its soft red, violet and teal diagram lines, its Pmax bands, and its salmon and green labels (it was a light theme) (#25)

## 1.1.47 (2026-12-26)

- New: two more colour themes in **View ▸ Appearance**: **Gordon's Classic**, a light look in the classic Windows greys and steel blue with yellow tips, and **Amber Dark**, a dark look with amber highlights. Pick one, press Apply; both colour the window, tabs and scroll bars. A preset of your own that already had one of these names keeps its colours as "Name (2)"

## 1.1.46 (2026-12-26)

- Fixed: a load's **Shot group** tab now opens as you left it after you save, close and open the load again: the same zoom and position, so the pictures, the statistics box and notes keep their size on screen instead of growing and moving off the edge. Your zoom is saved with the load; a picture you never zoomed, or a load from Gordon's Reloading Tool, still opens fitted (#24, reported by Charlie)

## 1.1.45 (2026-12-26)

- New: a load's **Shot group** tab keeps your view. Zoom in or drag the picture, switch to another tab and come back: the picture is where you left it, and the statistics box keeps its size and place on the target. With **Show in report** ticked, the report prints that same view. The Fit button, or a new picture, shows the whole picture again (#23, Scotty-B's request)

## 1.1.44 (2026-12-26)

- Fixed: Measurement ▸ Import ▸ Garmin Xero now reads files saved by the ShotView app in another language, such as German (Tempo, Durchschnitt, decimal commas like "826,9" and "7.642,6"). Before, GMP said it could not find any data in them (#22, reported by dingolino)

## 1.1.43 (2026-12-26)

- New: the Report Designer has two more built-in reports, **CIP Cartridge Legend** and **CIP Chamber Legend**: the symbol references for the cartridge and chamber drawings in the GMP report format, every section with the same column widths so the meanings line up. Like GMP standard they can't be changed, but Duplicate makes your own copy. The old symbol-reference pages stay as they were (Charlie)
- New: in the Report Designer's list the built-in reports are blue buttons and your own reports orange (Charlie)
- New: report designs can hold a **Text line** (in the item list under Text): a label and a line of your own text, with **//x//** for bold italic

## 1.1.42 (2026-12-26)

- New: Help ▸ **Symbols and abbreviations…**: one page that explains the short names and symbols GMP shows in its fields, results, diagrams and measurements (V₀, Pmax, Ba, a0, z1, Aeff, OBT, BT, CBTO, BBTO, ES, SD and more), with links to the pages that go into detail. Also in the help Contents and the FAQ (Scotty-B's request)
- New: a **GMP Web** help page: the File menu items GMP Web adds (Open from this device…, Save a copy to this device, Share…, Loads folder…), where your loads are kept, moving a load between devices, and what to do when GMP Web says it is already open in another tab (Charlie)
- Fixed: the help page "Where does GMP Web keep my loads?" named the old menu items Download .grtload and Upload .grtload…; it now names Save a copy to this device and Open from this device…

## 1.1.41 (2026-12-26)

- New: Powder Calibration: a **Remember my settings** tick at the bottom of the window. Ticked, the window opens with your own lock boxes, models to fit and pressure weight, kept from version to version; unticked (as at first), it opens with the usual settings as in 1.1.40 (Charlie)

## 1.1.40 (2026-12-26)

- Changed back: Powder Calibration starts with the lock boxes as in 1.1.38 and before, for every load. 1.1.39 changed this and has been withdrawn; 1.1.40 is 1.1.38 with nothing else changed

## 1.1.39 (2026-12-26)

- Withdrawn the same day; replaced by 1.1.40

- Changed: Powder Calibration: when none of a powder's loads has a measured pressure, the window starts with every lock box ticked but Ba's, as the Ba only button does. Speeds alone settle Ba; with a0 and k free too, two close charges let the fit follow the chronograph's noise and give a pressure and burnout that can be far off (one .308 Win load went from about 47,700 psi with burnout near the muzzle to 53,000 psi with burnout at 9.1 in). Loads with a measured pressure start as before, and every box can still be changed (#15, reported by Gunpowder Badger)

## 1.1.38 (2026-12-26)

- Fixed: Appearance: the colors color_diagram_area_pmax, color_diagram_area_pmax15 and color_diagram_area_pmax25 now fill the pressure zones on the results diagram: above Pmax, from Pmax −15 % up to Pmax, and from Pmax −25 % up to Pmax −15 %. Before, changing them did nothing (#19, reported by TITI.4600)
- Fixed: Projectile ▸ Construction / Material: the UBCS window is wider, so the Core bond list on the right is no longer cut off on macOS (#18, reported by George (ZA))
- Fixed: Shot Group: every group now uses the same reference distance, also groups added before it was set. Before, a group added before the reference was set kept a blank copy and measured nothing (#16, reported by Gunpowder Badger)

## 1.1.37 (2026-12-25)

- Changed: Measurements: "Fold" and "Unfold" are now "Collapse" and "Expand", the words Gordon's Reloading Tool uses, and the two buttons next to "Show in report" are now one: it collapses every charge while any is open, and expands them all when all are collapsed (Charlie).
- Changed: Measurements: the arrows now point the way the lines will go: down to expand a charge (or a shot's tracking points), up to collapse it. Gordon's Reloading Tool showed a right arrow to expand (Charlie).

## 1.1.36 (2026-12-25)

- Fixed: Results: the charges on the loading ladder's tabs, and the charge in the results heading, now use the unit chosen for Powder mass (grains or grams) and change with it. Before, they stayed in the other unit (#14, reported by Charlie)

## 1.1.35 (2026-12-25)

- Changed: Measurements: on the Chart tab the shot table now opens at the top left of the chart, like Gordon's Reloading Tool, so it no longer covers the average line between charge steps. A thin dotted line leads from the table to its shots.
- New: Measurements: point at a shot on the chart and its velocity or pressure is framed in the table, with a dotted line to the shot, like Gordon's Reloading Tool.

## 1.1.34 (2026-12-25)

- Changed: a charge too small or too high now gives no result, as in Gordon's Reloading Tool: the warning shows, the numbers and charts stay blank. Before, GMP showed numbers next to the warning. Loads at their own charge are not affected; light ladder steps and Auto calibration targets that fall in this range now come out blank.
- New: Gordon's model adds notes under a valid result: friction energy below zero, shot shell loads are experimental, compressed charge (load ratio over 103 %), a load ratio of 115 % or more will hardly fit, and less than 85 % of the powder burnt in the barrel (not for shot shells). Powder Search marks compressed charges from 103 % too (was 105 %).
- New: typed values outside these limits are refused, as in Gordon's Reloading Tool: barrel length up to 2000 mm, twist 0 or more, Ba 0.1 to 15, k 1.0001 to 1.5, powder temperature −20 to 60 °C. Values already in a load file are kept.
- Fixed: the powder's zb search starts from 0 each time, so a powder used again never keeps an older value.

## 1.1.33 (2026-12-25)

- New: Measurements: the Chart tab draws chrono results like Gordon's. Each session's shots are joined by a line (per shot, and one line per session in v~p), the average line has a filled box with its value on the left end (for example 2867.8 ft/s), and the axes leave room around the data on round numbers. Requested by Scotty-B.

## 1.1.32 (2026-12-24)

- Fixed: a load's Shot group tab now takes a picture pasted with Ctrl+V (Cmd+V on macOS), straight after the tab is added, or a picture file dropped on its empty area. Before, only the separate Shot group window did; on the tab both did nothing (#13, reported by Scotty-B)

## 1.1.31 (2026-12-24)

- New: Measurements: Paste works on the blank part of a tab that already has charges (or its header row), not only on a charge's name line. The copied charges are added after the last one.
- New: Measurements: with charges copied, right-click a charge of the same mass and choose "Paste and merge shots into …": the copied shots join that charge, no new charge, and its summary counts them all.
- New: Measurements: select two or more charges of the same mass and choose Merge charges: their shots go into the first one and the others are removed. One Undo puts them back. No more zero-velocity placeholder shot (asked for by Charlie)

## 1.1.30 (2026-12-24)

- New: Measurements: the arrow next to a charge now folds it down to its name line, as in Gordon's Reloading Tool; unfold it and the shots and summary show as Show shots / Show summary say. The fold is saved with the load.
- New: Measurements: two buttons next to "Show in report" fold or unfold every charge at once.
- New: Measurements: Shift+click selects every charge, or every shot, from the last one you clicked to this one, as in other programs. Ctrl/Cmd+click still adds or removes one (all three asked for by titi, approved by Charlie)

## 1.1.29 (2026-12-24)

- New: File ▸ Open (or dropping a file on the window) also opens load files (.dat) as a new load. GMP looks up the caliber, bullet and powder by name and tells you what it found; a caliber it can't find can be saved as your own. Powder data is never brought in.
- New: Caliber Database ▸ Import… also opens caliber lists (.vol), with the same tick list as bullet lists. Calibers you already have, or that the GMP Database holds by that name, start unticked.
- New: before any of these imports, a note asks you to check the values: units are converted, so small rounding differences can appear.

## 1.1.28 (2026-12-24)

- Fixed: a Shot group tab's title could not be changed. It is now a box like the Note, Measurement and Pictures tabs' titles: type a new name and press Enter (or click elsewhere); Esc puts the old one back, and Undo works (#12, reported by Gunpowder Badger).

## 1.1.27 (2026-12-24)

- New: Projectiles Database ▸ Import… also opens bullet lists (.bul). A window lists the file's bullets with the values GMP will use; tick the ones you want. Bullets you already have, or that the GMP Database already holds, start unticked. Names keep the maker's product code, and a value the list leaves out gets a default that the bullet's note mentions.

## 1.1.26 (2026-12-24)

- Changed: a value you measure yourself shows red (unverified), orange (entered by you) or green (verified by you) in the colour of its text, in place of the thick coloured frame round its box. The box looks like any other value's, with the same line under it that shows when the mouse is over it. A wrong value keeps its red frame. Suggested by Scotty-B.

## 1.1.25 (2026-12-24)

- Fixed: OBT Auto Fit's table showed each string's values under the wrong headings since 1.1.20 ("Peak after" under "Gap after"), and the gap after the fit was cut off at the right edge, however wide the window. Every value now sits under its own heading.
- Fixed: File ▸ Export results-diagram as picture in the dark style drew some text in black, unreadable on the dark background: the projectile and propellant in the result line, the second result line and rows such as spin, load ratio and burnt share. All text now has the picture's text colour, in the light style too.
- Fixed: the cartridge and chamber drawing-letter pages lost the end of a few rows on screen (δ, H2 and P2, for example "at distance" without L3). The printed pages were already whole.
- Changed: the OBT help no longer calls half-nodes the points halfway between nodes. A half-node is node N + ½ in Long's formula, as in Gordon's Reloading Tool, so its time is not exactly the midpoint. The calculation is unchanged.
- Changed: the Parametric powder search help and its message now say that a pressure, velocity, BT or BLT target counts only with both a min and a max; a target typed without them is ignored, as in Gordon's Reloading Tool.

## 1.1.24 (2026-12-24)

- Changed: 18 of the powders fitted for Kolbe's model have a vivacity 0.01 lower or higher (for example H4831 41.56 → 41.55, RL 16 44.78 → 44.79), refitted for the 0.1 µs time step from 1.1.21. Each fit matches its book loads as closely as before (within 0.005 %), and model speeds move by 0.7 fps at most.

## 1.1.23 (2026-12-24)

- Changed: Cancel in the "No exact match" question (asked when you click a caliber, projectile or powder name that is in neither database exactly) now opens the whole list, as in Gordon's Reloading Tool, so you can pick another entry without saving this one first. Before, Cancel closed the question and nothing opened.

## 1.1.22 (2026-12-23)

- Fixed: the Initial pressure row is now the load's own initial pressure, the value the calculation uses, as in Gordon's Reloading Tool. Before, the row showed the bullet's initial pressure, so a load could run at 0 while the row said 250 bar, and typing the shown value back saved nothing. A gun picked from the Gun Database no longer changes it (#11, reported by Gunpowder Badger, found by Charlie).
- Note: a load saved with an initial pressure of 0 now shows 0 in the row, as Gordon's Reloading Tool does; type the value you want there (Gordon's default is 250 bar, 3626 psi). The row follows the general pressure unit setting.
- New: click anywhere on a result value above the diagram (the number or its unit) to change its unit, as in Gordon's Reloading Tool; the mouse over it shows a hand and a highlight.
- New: the line between names and values in the property lists can be dragged, as in Gordon's Reloading Tool. Each list keeps its width, and View ▸ Reset Window Positions puts it back.
- Changed: the unit ruler stands upright, as in Gordon's Reloading Tool.

## 1.1.21 (2026-12-23)

- Faster: Kolbe's model runs about 5 times faster (it now calculates in time steps of 0.1 µs instead of 0.02 µs). Results move by less than 0.003 % in speed and 0.01 % in pressure over GMP's 104 test loads, and no load changed between valid and invalid. Loads with a ladder and measured strings feel the difference most, in GMP Web above all.

## 1.1.20 (2026-12-23)

- New: OBT Auto Fit shows the predicted peak pressure before and after the fit, in each row and for the highest ticked charge. When the fit moves Ba, a0 or k a long way (Ba over 25 %, 1+a0 over 50 %, k over 3 %), or when the predicted speed goes up while the predicted pressure goes down, it no longer says "Good fit": it says the speeds match better but the fit's pressures can't be trusted, and why. Use this powder still works.
- New: when your measured strings near the current charge run more than 2 % faster than the model, the main window's warnings say so: the real pressure is likely higher than shown, so calibrate the powder first. The results themselves don't change.
- Added: the texts for GMP Web's new Delete in File ▸ Open from loads folder…, which removes a load or all recovered copies (26 languages).
- Changed: the Mac install steps in the README say in bold not to press Return before you drag the folder in.

## 1.1.19 (2026-12-23)

- Added: Help ▸ Questions and answers has "Where does GMP Web keep my loads?": the browser version keeps your loads in that browser on that device only, so another browser, phone or computer starts empty; File ▸ Download .grtload and Upload .grtload… move a load between them.
- Added: GMP Web says the same once, the first time you save a load in the browser version (26 languages).

## 1.1.18 (2026-12-23)

- The same app as 1.1.17, released again under a new number: the 1.1.17 download was taken down and replaced by this one. If you already have 1.1.17, nothing changes. What 1.1.17 brought:
- Security: each release now has a SHA256SUMS file next to its zips, and published releases can no longer be changed (GitHub immutable releases), so you can check that a download is the one we released; SECURITY.md says how. Security problems go privately to GitHub's Security tab ▸ Report a vulnerability, or by DM to an admin, never in #bugs.
- Security: reading an Excel (.xlsx) file now also counts what each part really unpacks to, not only what the file says, so a damaged or crafted file is refused before it can use much memory.
- Changed: the Linux Docker installer says, before it adds you to the docker group, that being in that group is the same as having admin (root) rights on the computer.
- Removed: old database-update tools that were in the source but never part of the app (nothing changes in GMP).

## 1.1.17 (2026-12-23)

- Taken down the same day and replaced by 1.1.18, the same app.

## 1.1.16 (2026-12-23)

- New: the Parametric powder search's Find searches only the manufacturers ticked in the Propellant Database's Manufacturer filter, so the makers you can't buy stay out of the list. Change that filter to search more or fewer makers; a line in the search window says how many are searched while some are left out, and the database window's "Remember my settings" keeps it for the next start. (thanks, Charlie)

## 1.1.15 (2026-12-23)

- New: a window you resize opens at that size the next time, as in Gordon's Reloading Tool: the Cartridge Designer, the Caliber, Projectile and Propellant Database windows (each its own), and the other resizable windows. The sizes are kept in your session, so deleting session.json starts them all at the default again; a window you never resize keeps following the text size. (thanks, Charlie)
- Fixed: the Optimal Barrel Time (OBT) and Propellant Temperature Coefficients windows showed velocity (and the OBT summary pressure) in the View ▸ Units system's unit, even when you had clicked that unit over the diagram to pick another one; they now use the same units as the main window's results. (#10, reported by TITI.4600)

## 1.1.14 (2026-12-23)

- Fixed: in the Parametric powder search, a value typed in a box (tolerance, shot development targets and limits) is now taken when you press Enter, as in the main window; it waited until you clicked another box. Enter again reopens the same box with its value selected. (#9, reported by Desert-Wind)

## 1.1.13 (2026-12-23)

- Changed: the toolbar's Gun Database button shows its rifle in a lighter gunmetal grey, so it stands out on the dark look's buttons too (it was nearly the button's own colour); the light look keeps a clear rifle. (thanks, George (ZA))

## 1.1.12 (2026-12-23)

- Changed: the cartridge's Max. allowed pressure and the results' pressures now share one unit: change either one's unit (the ruler next to the value; on a result row it shows while the mouse is over it) and the other follows, so psi there means psi in the results too. (#7, thanks, George (ZA))

## 1.1.11 (2026-12-23)

- Changed: the Projectile Database's table now takes most of the window width (it has no drawing or picture on the right, only the selected projectile's values), and wherever you drag the divider between the table and the values is kept for next time, in each database window. (#6, thanks, George (ZA))

## 1.1.10 (2026-12-23)

- Fixed: with the Chamber tab picked under the drawing, the toolbar's drawing button opens the chamber drawing but its tip still said "Cartridge drawing". The tip now says "Chamber drawing" while the Chamber tab is picked, in every language (#5, thanks, George (ZA))

## 1.1.9 (2026-12-22)

- Fixed: Case Volume in g H₂O showed only 2 decimals, so a typed 3.5651 read 3.57. It now shows 4, like inches and in³. GMP always used the full value you typed, so results don't change (#4, thanks, Gunpowder Badger)

## 1.1.8 (2026-12-22)

- Expert view: the results and diagram column can sit on the left, in the middle (between the cartridge column and the projectile and powder column) or on the right: View ▸ Results & diagram ▸ Column on the left / in the middle / on the right. Each column keeps its width and can still be resized; Expert and Compact mode each remember their own choice, and View ▸ Reset Window Positions puts the results back on the right (thanks, Gunpowder Badger)

## 1.1.7 (2026-12-22)

- French: the translation has been reviewed and corrected by Mat30260, a longtime user (clearer field names, rifling and seating terms); credited in NOTICE (thanks, Mat30260 and Charlie)

## 1.1.6 (2026-12-22)

- Cartridge database: Copy of a cartridge from GMP's own database no longer brings its Description/Note along, so the field is empty for your own notes (thanks, Charlie)

## 1.1.5 (2026-12-22)

- NOTICE (also shown in Help ▸ About): Charlie's updated credits, with Gordon's full name, a new order, a blank line between people, and a credit for Dewey's work on the Cartridge/Caliber database

## 1.1.4 (2026-12-22)

- The cartridge, projectile and powder rows that start each section of the property grids (Compact View too) are now tinted blue, so it is easier to see where a new section begins (thanks, HockeyDad6631)

## 1.1.3 (2026-12-22)

- Results export: an ODS file of a loading ladder now has a Ladder sheet with every charge side by side, one column per charge (Charge 1, Charge 2, …, the same names every time) and one row per value, ready to copy into another spreadsheet. The sheet for each charge is still there (thanks, Mike Mahler)

## 1.1.2 (2026-12-22)

- Shot groups: click the unit beside Shoot distance or Reference distance (the small ruler) to switch it between yards and metres, or inches and mm. The group sizes follow the length unit, the file stays the same, and the next window remembers your choice (#2, thanks, badger.106)

## 1.1.1 (2026-12-22)

- Start-up: clicking a new GMP version while an older one is still open (or one that is closing) now opens the new version, instead of nothing happening (#288)
- Ballistic calculator: a note under the table now says why wind drift and windage aren't zero in still air: they include spin drift while it is ticked, and Coriolis when it is on. Aerodynamic jump moves the drop, and only in a crosswind. A left-hand twist turns them the other way. All 26 translations have the note (#3, asked for by BNP1)

## 1.1.0 (2026-12-21)

- Ballistic calculator: click the unit beside a box (the small ruler) to switch that box alone, for example Length in inches, Zero range in metres or Station pressure in mmHg, while the rest stay in your units. The value is kept, the table follows Step's unit, and the next window remembers your choices. Thanks, badger.106, Charlie and Hackstock | Stefan
- Ballistic calculator: the Columns… button chooses which table columns to show. An unticked column also stays out of Copy table and Export as CSV, for a tidy print-out, and the next window remembers it. Thanks, badger.106
- Fixed: unzipping a new version over an older GMP folder left FREESHOTER's Reloading Toolkit in the Plugins menu; GMP now skips that folder

## 1.0.0 (2026-12-21)

- First public release of GMP (GRTMultiPlatform), the XquiziT Arms rewrite of Gordon's Reloading Tool for Windows, macOS and Linux, with Charlie's databases built in. Thank you, Charlie
- The database windows' first tab now reads "GMP Database" (was "User Selected Database"), in every language
- When a new version is out, the check at start opens the Update Check window once for that version; after that the Update button shows it. GMP never downloads or installs anything itself
- Help ▸ Discord and the update check now point at GMP's public Discord server and the GitHub releases page
- Every zip comes with two plugins, Miller Stability and ShotMarker Import. FREESHOTER's Reloading Toolkit is left out of the Windows zip until its open bugs are fixed
- ShotMarker Import 0.2.2: shot groups it writes into a load now show in Gordon's Reloading Tool too
- Fixed: opening a project whose loads were already open in another window gave an empty window, and saving it emptied the project; those loads now move into the project's window (reported by BNP1)
- Fixed: a project from Recently used projects or Open Project opened on its first tab; it now opens on the tab that was active when it was saved, and so do windows reopened at start
