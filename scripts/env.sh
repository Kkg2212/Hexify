# Finds the .NET SDK without changing your shell profile. Source this file: . scripts/env.sh
if command -v dotnet >/dev/null 2>&1; then
  DOTNET_ROOT="${DOTNET_ROOT:-$(dirname "$(readlink -f "$(command -v dotnet)")")}"
elif [ -x "$HOME/.dotnet/dotnet" ]; then
  DOTNET_ROOT="$HOME/.dotnet"; PATH="$DOTNET_ROOT:$PATH"
else
  echo "The .NET 10 SDK is needed: https://dotnet.microsoft.com/download/dotnet/10.0" >&2; return 1 2>/dev/null || exit 1
fi
export DOTNET_ROOT PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
