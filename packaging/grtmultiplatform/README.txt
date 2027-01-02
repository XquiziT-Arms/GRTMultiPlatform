GRTMultiPlatform - free software from XquiziT Arms (GPL-3.0): share it as you like.

GRTMultiPlatform runs on Windows 10 and 11, macOS 12 (Monterey) or later, and Linux. It opens
and saves the .grtload files of Gordon's Reloading Tool and computes them the same way. It uses
its database of calibers, bullets and powders, which comes in this zip, kept up to date by
Charlie (see "The database" below).

Copyright © 2026 XquiziT Arms; our code is under the GNU General Public License v3.0
(LICENSE.txt). NOTICE.txt says what it does not cover and lists the third-party licences.

Running it
  Windows: double-click GRTMultiPlatform.exe. If SmartScreen warns you, choose "More info" and
           then "Run anyway".
           If the app closes at once with nothing shown, Windows 11's Smart App Control may be
           blocking it: it only runs code-signed apps, and this one isn't. Turn it off in
           Windows Security > App & browser control > Smart App Control settings (on many
           Windows 11 builds it can't be turned back on without resetting Windows), or use
           GMP Web in your browser: https://xquizit-arms.github.io/GMPWeb/
  macOS:   do this once for each new version, before you open the app:
             1. Put this GRTMultiPlatform folder where you want to keep it.
             2. Open Terminal (press Cmd+Space, type Terminal, press Return).
             3. Drag the file "Unblock GRTMultiPlatform.command" from this folder onto the
                Terminal window, then press Return. Terminal says "Done: GRTMultiPlatform is
                unblocked." (Double-clicking that file doesn't work: macOS blocks it too.)
             4. Double-click GRTMultiPlatform.app.
           Or by hand, in place of step 3: type this, with a space at the end, and don't press
           Return yet:
                  xattr -dr com.apple.quarantine
           then drag this GRTMultiPlatform folder onto the Terminal window and press Return. If
           it worked, Terminal shows no message.
           This tells macOS that you trust this download (the app and its plugins aren't
           notarised by Apple); it doesn't change any other macOS setting. If you skip it, macOS
           may say that it can't check the app or that the app is damaged. If you see that
           message, choose Cancel or Done, not Move to Trash, and do the steps above. Don't use
           "Open Anyway" in System Settings: macOS may then run the app from a temporary copy
           that can't see the database or plugins here.
  Linux:   the program is the file named just GRTMultiPlatform (no extension) in this folder;
           the .dll and .so files next to it are its parts. Tested on Ubuntu 24.04, 22.04 and
           20.04 (so Zorin OS 16 and 17 too).
           To install it: open a terminal in this folder and run ./install.sh (or right-click
           install.sh and choose "Run as a Program"). It checks the app starts here, copies it to
           ~/.local/share/GRTMultiPlatform and adds GRTMultiPlatform to your applications menu and
           your desktop. To update, unzip the new version and run its install.sh: the menu entry
           and icon keep working, and your loads and settings stay. ./install.sh --uninstall
           removes the menu entry and icon again.
           Or just run ./GRTMultiPlatform from here. It needs OpenSSL 3 (libssl3) and ICU
           (libicu), which desktop distributions already have. Without OpenSSL it stops with
           "No usable version of libssl was found"; install it with e.g. sudo apt install libssl3.
           On any distribution, or if install.sh says it can't start: run ./install-docker.sh.
           It installs Docker if needed (it asks first), copies the app to
           ~/.local/share/GRTMultiPlatform and adds GRTMultiPlatform to your applications menu;
           the app then runs in Docker with every library it needs. Your files and printers
           work as usual, but web links and "show in folder" don't open from inside Docker.
           Docker here is for the libraries, not a sandbox: the app can read and write your home folder.
           To update, run the new version's install-docker.sh; ./install-docker.sh --uninstall
           removes it again (your loads and settings stay). An update keeps a shipped file you
           changed, such as a saved template load or plugin settings, and puts the new version's
           copy next to it as <name>.new.

The database
  The database comes with the app, in the Database folder next to GRTMultiPlatform. On macOS it is
  inside the app, at GRTMultiPlatform.app/Contents/MacOS/Database (right-click the app > Show
  Package Contents, then Contents > MacOS). Charlie keeps it up to date; each new version brings
  its newest copy.
  Keep the Database folder with the app. The powder pictures are John Perry's, who made them for
  Gordon's Reloading Tool and gave them to the public domain. Never use them to identify an
  unknown powder.
  Extras > Edit database works on a copy in your user data: it never changes the shipped one.

Keep the plugins folder next to the app.
The Loads folder is for your load files: Open and Save start there for a load that was never
saved. Double-click the path line above a load's inputs to show the file in its folder.
The very first start opens a new, empty load; after that the app reopens the loads you had open
when you quit.
The very first start also copies your own entries (calibers, projectiles, powders and guns) from
Gordon's Reloading Tool on this computer; its files are only read, never changed. To start
without them, rename %AppData%\GordonsReloadingTool (for example to GordonsReloadingTool-off)
before the first start. You don't need to rename it back, and nothing is lost in Gordon's
Reloading Tool: the next time you add to your user data there, it writes a fresh set of these
files. (This app copies only while it has no entries of its own.)

Portable (USB stick)
  On the very first start the app asks Local or Portable. Local keeps your user database,
  report designs and settings in your user profile, like Gordon's Reloading Tool. Portable keeps them in a
  UserData folder next to the app, so they go with this folder. A UserData folder you make
  yourself does the same; if it is empty, the app offers to copy your data from this computer
  into it. When you unzip a new version next to (or one folder away from) a portable copy, its
  first start offers to copy that copy's UserData folder and loads over (and the database,
  if the new folder has none); the old copy is only read. Copying the UserData folder and your loads by hand works too.
  Back home from the range, Extras > Bring back changes... on your computer's copy brings in what the stick's
  copy added or changed: choose the GRTMultiPlatform folder on the stick (or its UserData folder), and the app
  lists the new and changed calibers, bullets, powders, guns, BNP1 powders, files and loads. A row this copy
  changed later starts unticked. Bring back merges entry by entry, deletes nothing, keeps a .bak copy of each
  replaced file, and only reads the stick.

Options (command line)
  --db <path>        use a different GordonsReloadingTool.db or Database folder
  --plugins <dir>    use a different plugins folder
  <file.grtload>     open these loads at start
  --selftest [file.grtload]
                     check the build without opening a window: compute the load (a new empty one when you name none), open the
                     database (if it is there yet), then print the result. On Windows run it from cmd as
                     start /wait GRTMultiPlatform.exe --selftest
                     so the prompt waits for the result

Plugins
  See plugins/README.txt. Every zip comes with one plugin, Miller Stability.
  ShotMarker exports (.csv, .tar) are imported by GMP itself: + tab or a Measurements tab's
  import menu. To add another plugin of Gordon's Reloading Tool, copy its folder into plugins/
  (Windows plugins only run on Windows). Plugins started from the toolbar connect to the
  program that started them. A plugin started on its own connects to port 32035, which Gordon's
  Reloading Tool also uses: if it is running too, it reaches whichever program started first.
