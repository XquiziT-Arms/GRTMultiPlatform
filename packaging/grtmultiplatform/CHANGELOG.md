# GRTMultiPlatform changelog

Newest first.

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
