#!/bin/sh
set -eu
version=0.2.0
prefix="$HOME/.local"
uninstall=0
while [ "$#" -gt 0 ]; do
  case "$1" in
    --prefix) [ "$#" -ge 2 ] || { echo "Missing prefix" >&2; exit 2; }; prefix=$2; shift 2 ;;
    --uninstall) uninstall=1; shift ;;
    --help|-h) echo "Symphony 0.2.0 Linux AMD64 installer [--prefix DIR] [--uninstall]"; echo "Default: \$HOME/.local (no sudo or shell-profile changes)"; exit 0 ;;
    *) echo "Unknown installer option: $1" >&2; exit 2 ;;
  esac
done
case "$(uname -m)" in x86_64|amd64) ;; *) echo "This installer requires Linux AMD64." >&2; exit 1 ;; esac
[ "$(uname -s)" = Linux ] || { echo "This installer requires Linux." >&2; exit 1; }
[ -n "$prefix" ] || { echo "Empty prefix is not allowed." >&2; exit 2; }
case "$prefix" in /*) ;; *) prefix="$(pwd)/$prefix" ;; esac
bin="$prefix/bin/symphony"
share="$prefix/share/symphony"
marker="$share/.symphony-install"
signature="Symphony 0.2.0 installer"
for path in "$prefix/bin" "$prefix/share" "$share" "$bin" "$marker"; do
  [ ! -L "$path" ] || { echo "Symbolic-link installation targets are not supported." >&2; exit 1; }
done
owned=0
if [ -f "$marker" ]; then
  { [ "$(cat "$marker")" = "$signature" ] || [ "$(cat "$marker")" = "Symphony 0.1.52 installer" ] || [ "$(cat "$marker")" = "Symphony 0.1.53 installer" ]; } || { echo "Invalid installation marker." >&2; exit 1; }
  owned=1
fi
if [ "$uninstall" -eq 1 ]; then
  [ "$owned" -eq 1 ] || { echo "No managed Symphony installation found." >&2; exit 1; }
  for name in LICENSE README.md DOTNET-LICENSE.txt DOTNET-THIRD-PARTY-NOTICES.txt; do
    [ ! -L "$share/$name" ] || { echo "Unexpected symlink." >&2; exit 1; }
  done
  rm -f -- "$bin" "$share/LICENSE" "$share/README.md" "$share/DOTNET-LICENSE.txt" "$share/DOTNET-THIRD-PARTY-NOTICES.txt" "$marker"
  rmdir -- "$share" 2>/dev/null || true
  echo "Symphony removed. Unrelated files have been preserved."
  exit 0
fi
if [ "$owned" -eq 0 ]; then
  if [ -e "$bin" ] || { [ -d "$share" ] && [ -n "$(ls -A "$share")" ]; }; then
    echo "Installation target exists and is not owned by Symphony. Choose another --prefix." >&2
    exit 1
  fi
fi
payload_line=$(awk '/^__SYMPHONY_PAYLOAD__$/ {print NR+1; exit}' "$0")
[ -n "$payload_line" ] || { echo "Installer payload not found." >&2; exit 1; }
tmp=$(mktemp -d)
trap 'rm -rf -- "$tmp"' EXIT HUP INT TERM
tail -n +"$payload_line" "$0" | tar -xzf - -C "$tmp"
for name in symphony LICENSE README.md DOTNET-LICENSE.txt DOTNET-THIRD-PARTY-NOTICES.txt; do
  [ -f "$tmp/$name" ] && [ ! -L "$tmp/$name" ] || { echo "Invalid payload: $name" >&2; exit 1; }
done
mkdir -p -- "$prefix/bin" "$share"
for name in LICENSE README.md DOTNET-LICENSE.txt DOTNET-THIRD-PARTY-NOTICES.txt; do
  [ ! -L "$share/$name" ] || { echo "Unexpected symlink." >&2; exit 1; }
done
printf '%s\n' "$signature" > "$marker"
install -m 755 -- "$tmp/symphony" "$bin"
for name in LICENSE README.md DOTNET-LICENSE.txt DOTNET-THIRD-PARTY-NOTICES.txt; do
  install -m 644 -- "$tmp/$name" "$share/$name"
done
echo "Symphony installed at $bin"
case ":$PATH:" in *":$prefix/bin:"*) ;; *) echo "If needed, add $prefix/bin to your PATH."; esac
echo "To uninstall, run this installer again with --uninstall (and the same --prefix, if used)."
exit 0
__SYMPHONY_PAYLOAD__
