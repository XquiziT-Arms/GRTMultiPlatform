# Sourced by the hand-run build scripts. global.json asks for .NET SDK 10, which is installed in ~/.dotnet10 next to
# SDK 8 (for older checkouts); the issue watcher sets the same in its launchd job.
if [ -x "$HOME/.dotnet10/dotnet" ]; then
  export DOTNET_ROOT="$HOME/.dotnet10" PATH="$HOME/.dotnet10:$PATH"
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet --list-sdks 2>/dev/null | grep -q '^10\.' ||
  { echo "needs .NET SDK 10 (see global.json); install it into ~/.dotnet10 with dotnet-install.sh" >&2; return 1; }
