<p align="center">
  <img src="docs/branding/xquizit-arms-logo.png" alt="XquiziT Arms" width="480">
</p>

# <img src="packaging/grtmultiplatform/GRTMultiPlatform.png" alt="" width="48" align="top"> GRTMultiPlatform

A free, cross-platform rewrite of Gordon's Reloading Tool for internal-ballistics load development, for Windows,
macOS and Linux. It opens and saves the .grtload files of Gordon's Reloading Tool and computes them the same way,
using its powder, bullet and cartridge database.

GRTMultiPlatform is made by XquiziT Arms. It is **not affiliated with Gordon's Reloading Tool or grtools.de**;
please don't ask the Gordon's Reloading Tool team for help with it.

> **Safety:** load data and predictions are estimates, not tested loads. Always start low, work up carefully, and
> check published load data. You use this software and its results at your own risk.

![GRTMultiPlatform on Windows: a load's inputs, results and pressure curve](docs/screenshots/windows.png)

![GRTMultiPlatform on Windows: a ladder's chronograph velocities against the simulated V0 (the former Chrono plugin; now Measurement ▸ Chrono vs Sim..)](docs/screenshots/chrono-vs-sim.png)

![GRTMultiPlatform on macOS: a ladder with imported chronograph sessions](docs/screenshots/macos.png)

## Download

Get the zip for your system from the [latest release](../../releases/latest):

| System | Zip |
|---|---|
| Windows 10/11 (64-bit) | `GRTMultiPlatform-<version>-build<n>-win-x64.zip` |
| macOS, Apple silicon (M1 and later) | `GRTMultiPlatform-<version>-build<n>-osx-arm64.zip` |
| macOS, Intel | `GRTMultiPlatform-<version>-build<n>-osx-x64.zip` |
| Linux (64-bit) | `GRTMultiPlatform-<version>-build<n>-linux-x64.zip` |

Unzip it anywhere and keep the files together: the app needs the `plugins` and `Database` folders next to it. The
database of Gordon's Reloading Tool comes in the zip, kept up to date by Charlie.
The zip's `README.txt` has the details. Help ▸ Check for new version/update.. tells you when a new release is out.

Rather not install anything? **GMP Web** runs GRTMultiPlatform in your web browser, with the same engine and
Charlie's database: <https://xquizit-arms.github.io/GMPWeb/>. It all runs on your own computer; your loads are never sent anywhere.

## Running it

The apps are not signed or notarised, so Windows and macOS warn the first time.

- **Windows:** double-click `GRTMultiPlatform.exe`. If SmartScreen warns you, choose **More info**, then
  **Run anyway**. If the app closes at once with nothing shown, Windows 11's **Smart App Control** may be
  blocking it: it only runs code-signed apps, and this one isn't. Turn it off in **Windows Security > App &
  browser control > Smart App Control settings** (on many Windows 11 builds it can't be turned back on
  without resetting Windows), or use [GMP Web](https://xquizit-arms.github.io/GMPWeb/) in your browser.
- **macOS:** do this once for each new version, before you open the app:

  1. Unzip it and put the `GRTMultiPlatform` folder where you want to keep it.
  2. Open **Terminal** (press Cmd+Space, type `Terminal`, press Return).
  3. Type this, with a space at the end, and **don't press Return yet**:

     ```
     xattr -dr com.apple.quarantine 
     ```

  4. Drag the `GRTMultiPlatform` folder from Finder onto the Terminal window, then press Return. If it worked,
     Terminal shows no message.
  5. Double-click `GRTMultiPlatform.app`.

  This tells macOS that you trust this download; it doesn't change any other macOS setting. If you skip it, macOS may
  say that it can't check the app or that the app is damaged. If you see that message, choose Cancel or Done, not Move
  to Trash, and do the steps above. Don't use "Open Anyway" in System Settings: macOS may then run the app from a
  temporary copy that can't see the database or plugins.
- **Linux:** run `./install.sh` in the unzipped folder (tested on Ubuntu 24.04, 22.04 and 20.04): it checks the app
  starts, copies it to `~/.local/share/GRTMultiPlatform` and adds GRTMultiPlatform to your applications menu and
  your desktop. To update, run the new version's `install.sh`; `./install.sh --uninstall` removes the menu entry and
  icon again (your loads and settings stay). Or just run `./GRTMultiPlatform` from the folder. It needs OpenSSL 3
  and ICU, which desktop distributions already have; if it stops with "No usable version of libssl was found",
  install OpenSSL 3 (e.g. `sudo apt install libssl3`).
  On any distribution, or if `install.sh` says it can't start, run `./install-docker.sh` instead: it installs Docker if
  needed (it asks first), copies the app to `~/.local/share/GRTMultiPlatform` and adds GRTMultiPlatform to your
  applications menu. The app then runs in Docker with every library it needs. To update, run the new version's
  `install-docker.sh`; `./install-docker.sh --uninstall` removes it (your loads and settings stay).

**Your entries from Gordon's Reloading Tool.** On its very first start, GRTMultiPlatform copies your own entries
(calibers, projectiles, powders and guns) from Gordon's Reloading Tool on the same computer, so they are ready to use.
It only reads them: Gordon's Reloading Tool's files are never changed. If you'd rather start without them, then before
the first start of GRTMultiPlatform rename Gordon's Reloading Tool's folder, `%AppData%\GordonsReloadingTool` (paste
that into the File Explorer address bar), for example to `GordonsReloadingTool-off`. You don't need to
rename it back, and nothing is lost in Gordon's Reloading Tool: the next time you add to your user data there, it
writes a fresh set of these files. (GRTMultiPlatform copies only while it has no entries of its own.)

More options and the plugins are described in `README.txt` in the zip.

## Help, bugs and ideas

Join the GRTMultiPlatform Discord: **https://discord.gg/ngujG5n2au**

- Questions: #help
- Bugs: #bugs. One problem per post, with the app version (in the window title), your OS, the steps, and the
  .grtload file if you can. Each post becomes a public issue in this repo, with your Discord name on it.
- Ideas: #feature-requests
- New versions are announced in #gmp-releases (GMP Web: #gmp-web-releases, Ogive: #ogive-releases).

How to help: [CONTRIBUTING](CONTRIBUTING.md). Security problems: [SECURITY](SECURITY.md).

What changed in each version: [CHANGELOG](packaging/grtmultiplatform/CHANGELOG.md).

## Tribute to Gordon

Charlie's tribute to his friend Gordon, in his own words (also in the app: Help ▸ Charlie's tribute to Gordon).

**28.12.1975 - 19.01.2022**

There once was a man from Germany named Richard Gordon Faika. Prior to the unification of Germany his family was able to remove themselves from East Berlin to West Berlin. I only understand the route taken was not direct east to west across the border at the time. Gordon apparently studied to be a Mechanic, and supported himself, and family, through that type of work. When I became involved with Gordon’s Reloading Tool, he was employed by the Berlin Fire Department as a mechanic. He had become involved with the Atari computer groups as an enthusiast, and learned to program that platform early on. <https://atariuptodate.de/en/authors/richard-gordon-faika-1053>

Gordon also had interest in motorcycles and sidecars, and built several from parts available, mixing parts from several countries to make some unique rides. He additionally liked older, yet capable automobiles. I encourage readers to visit his Legacy website <https://www.grtools.de/doku.php?id=start> where one can see his various interests and accomplishments.

I retired July 2017, and moved to a small town where I could ignore the daily strife that assails the American working man. I have been an avid reloader since 1968, and upon retirement wanted to see if there was anything I could do to improve my abilities. I found Quickload, and purchased a copy. However, I found the software to be less than useful since there was no way to include data that I thought was pertinent. I did some web crawling, and ran into Gordon’s Reloading Tool, and grabbed a copy. It seemed just about what I was looking for. However, it contained few of the propellants I could obtain. I previously had tried to contact the Quickload people about this problem, only to be totally ignored. I contacted Gordon, and explained what I was looking for, a way to develop additional propellant models. He explained what data was needed, in a format that could be used easily, and with enough iterations that would allow a robust modeling.

I started sending him via email, carefully worked up Load Ladders that I had transcribed the chronograph data to a Notes Tab. After a short time, Gordon indicated that that was too much manual work, so he would design a chronograph importer if I would send him some sample files. A couple of days later he made available a new GRT version that included the feature. I then enquired if he could do a better job if I were able to include pressure readings, and he jumped at the chance. Therefore, I purchased a Pressure Trace 2 (PTii) strain gauge base system, and we worked out together how best to calibrate the readings I could obtain. I told Gordon that the PTii software was hard to use, and limited to only 10 shots per session, and there was no importer yet available. Well a couple of days later the importer was constructed for importing from the original PTii exports, but the data did not contain any PTii raw data, just a report of what the PTii program showed on screen. Another GRT User supplied the information that the PTii could be controlled by a cell phone Terminal app, and I was able to run through the PTii command structure and give that to Gordon. With about two weeks of effort across our Discord Direct Messaging, and with an average of 6 hours a day, Gordon was able to program a new Control application for the PTii that included the raw data, and dozens of other features that made operating a PTii so much more useable. This is GRTrace, and it can run as a GRT Plugin, or stand alone.

The point of the above passages is simply to illustrate how great it was to work with a person that I had seen only through video, and talked with only via some form of distance communications. I had never experienced working with someone that was as dedicated to improving the hobby as this man Richard Gordon Faika. It was a greater friendship than I had ever before experienced.

Sadly, Gordon was taken from us pretty suddenly on 19.01.2022. He left us with a Reloading Tool that is still very useful, but like all things, once the tool becomes unrenewable, there arises a demand for something more modern and updatable.

Hopefully, GRT Multi Platform will be that Reloading Tool. It is being built by people that want to emulate the spirit of the man we knew as Gordon – Richard Gordon Faika.

I hope he can give us his blessings.

Charlie Sears  
2026/12/18

## Credits

- **Gordon**, who wrote Gordon's Reloading Tool. GRTMultiPlatform follows his program, its calculations and its help pages.
- **Charlie**, who keeps the database up to date, tests every build and reports what doesn't match Gordon's Reloading Tool.
- **John Perry**, who made the powder pictures for Gordon's Reloading Tool and gave them to the public domain. Never use
  the pictures to identify an unknown powder.
- **Geoffrey Kolbe** (BNP1), whose book "Classical Internal Ballistics: For the Digital Age" (Pisces Press, 2025)
  the BNP1 model and the Black Powder Calculator are built on: its powder vivacities, its methods and its answers to
  our questions, used with his permission.
- **XquiziT Arms**, who wrote GRTMultiPlatform.

## Building from source

Needs the .NET 10 SDK (`global.json` pins 10.0.100; `. tools/dotnet-env.sh` uses the copy in `~/.dotnet10`). The app
itself targets net8.0. See [packaging/grtmultiplatform/README.md](packaging/grtmultiplatform/README.md) for the zips
and [src/README.md](src/README.md) for the code layout.

The database of Gordon's Reloading Tool is encrypted, and its passphrase is not in this repo. A build without it runs, but can't open
`GordonsReloadingTool.db` (it says it was built without the passphrase), and the tests that need the database skip.
Use the release zips to run the app.

## Licence

Our code is under the GNU General Public License v3.0; see [LICENSE](LICENSE). The database and short labels of
Gordon's Reloading Tool belong to its rights holders and are not covered by that licence; see [NOTICE](NOTICE).
