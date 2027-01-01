#!/usr/bin/env bash
#
# Installs Gambler.Bot on Ubuntu for the current user.
#
#   ./install.sh                   installs Gambler.Bot-linux-x64.AppImage from the current folder or the folder
#                                  of this script, or downloads the latest release when it is in neither
#   ./install.sh <AppImage file>   installs that file
#
# Do not run it with sudo: it asks for your password if it has to install system packages.
# Running it again replaces the app and keeps your settings.

set -euo pipefail

APPIMAGE_NAME="Gambler.Bot-linux-x64.AppImage"
DOWNLOAD_URL="https://github.com/Seuntjie900/Gambler.Bot/releases/latest/download/$APPIMAGE_NAME"

# The app updates itself by replacing its own file, so it has to be somewhere the user can write.
INSTALL_DIR="$HOME/.local/opt/gambler-bot"
LAUNCHER="$HOME/.local/bin/gambler-bot"
MENU_ENTRY="${XDG_DATA_HOME:-$HOME/.local/share}/applications/gambler-bot.desktop"

info() { printf '==> %s\n' "$*"; }
warn() { printf 'Warning: %s\n' "$*" >&2; }
die()  { printf 'Error: %s\n' "$*" >&2; exit 1; }

install_packages() {
    local libs missing=() sudo=()
    libs=$(PATH="$PATH:/usr/sbin:/sbin" ldconfig -p)

    # mounts the AppImage
    command -v fusermount >/dev/null || command -v fusermount3 >/dev/null || missing+=(fuse3)
    # .NET does not start without ICU; the -dev package has the same name on every Ubuntu version
    [[ $libs == *"libicuuc.so."* ]] || missing+=(libicu-dev)
    # the browser window for site logins and captchas
    [[ $libs == *"libwebkit2gtk-4.1.so.0 "* ]] || missing+=(libwebkit2gtk-4.1-0)
    # alert sounds; the app looks for libvlc.so, which is only in the -dev package
    [[ $libs == *"libvlc.so "* ]] || missing+=(vlc libvlc-dev)

    if (( ${#missing[@]} == 0 )); then
        return
    fi
    info "Installing system packages: ${missing[*]}"
    if (( EUID != 0 )); then
        sudo=(sudo)
    fi
    # a broken third-party repository makes the update fail, but these packages can still be available
    "${sudo[@]}" apt-get update || true
    if ! "${sudo[@]}" apt-get install -y --no-install-recommends "${missing[@]}"; then
        warn "could not install: ${missing[*]}"
        warn "without them the app may not start, log in to some sites or play sounds. To try again:"
        warn "  sudo apt install ${missing[*]}"
    fi
}

download() {
    if command -v curl >/dev/null; then
        curl -fL --progress-bar -o "$1" "$DOWNLOAD_URL"
    elif command -v wget >/dev/null; then
        wget -O "$1" "$DOWNLOAD_URL"
    else
        die "curl or wget is needed to download Gambler.Bot: sudo apt install curl"
    fi
}

main() {
    local source="${1:-}" script_dir dir

    case "$source" in
        -h|--help)
            echo "Usage: ./install.sh [path to $APPIMAGE_NAME]"
            echo "Without a path it uses the file next to it, or downloads the latest release."
            return ;;
    esac
    [[ -z "${SUDO_USER:-}" || $EUID -ne 0 ]] || die "run this without sudo; it installs for the current user"
    [[ $(uname -m) == x86_64 ]] || die "Gambler.Bot for Linux needs a 64-bit Intel or AMD computer, this is $(uname -m)"
    command -v apt-get >/dev/null || die "this script is for Ubuntu and needs apt-get"

    if [[ -n "$source" ]]; then
        [[ -f "$source" ]] || die "file not found: $source"
    else
        script_dir=$(dirname "${BASH_SOURCE[0]:-$0}")
        for dir in "$PWD" "$script_dir"; do
            if [[ -f "$dir/$APPIMAGE_NAME" ]]; then
                source="$dir/$APPIMAGE_NAME"
                break
            fi
        done
    fi

    install_packages

    # Everything is prepared here first, on the same disk, so a failure leaves an existing installation alone.
    mkdir -p "$INSTALL_DIR" "$(dirname "$LAUNCHER")" "$(dirname "$MENU_ENTRY")"
    work_dir=$(mktemp -d "$INSTALL_DIR/.install.XXXXXX")
    trap 'rm -rf "$work_dir"' EXIT

    if [[ -n "$source" ]]; then
        info "Installing $source"
        cp -- "$source" "$work_dir/app"
    else
        info "Downloading the latest release"
        download "$work_dir/app" || die "the download failed: $DOWNLOAD_URL"
    fi
    [[ $(od -An -tx1 -j8 -N3 "$work_dir/app" 2>/dev/null | tr -d ' ') == 414902 ]] || die "this is not an AppImage: ${source:-$DOWNLOAD_URL}"
    chmod 755 "$work_dir/app"
    (cd "$work_dir" && ./app --appimage-extract Gambler.Bot.png >/dev/null 2>&1 && [[ -f squashfs-root/Gambler.Bot.png ]]) \
        || die "the AppImage is damaged or incomplete: ${source:-$DOWNLOAD_URL}"

    install -m 644 "$work_dir/squashfs-root/Gambler.Bot.png" "$INSTALL_DIR/gambler-bot.png"
    mv -f "$work_dir/app" "$INSTALL_DIR/$APPIMAGE_NAME"

    cat > "$work_dir/launcher" <<'EOF'
#!/bin/sh
# Created by the Gambler.Bot install.sh.
# The AppImage keeps its settings and log in the folder it is started from, so it always has to be the same one.
data="${XDG_CONFIG_HOME:-$HOME/.config}/Gambler.Bot"
mkdir -p "$data" && cd "$data" || exit 1
exec "$HOME/.local/opt/gambler-bot/Gambler.Bot-linux-x64.AppImage" "$@"
EOF
    chmod 755 "$work_dir/launcher"
    mv -f "$work_dir/launcher" "$LAUNCHER"

    cat > "$MENU_ENTRY" <<EOF
[Desktop Entry]
Type=Application
Name=Gambler.Bot
Comment=Automated betting bot
Exec="$LAUNCHER"
Icon=$INSTALL_DIR/gambler-bot.png
Terminal=false
Categories=Utility;
StartupWMClass=Gambler.Bot.Desktop
EOF

    info "Gambler.Bot is installed. Start it from the applications menu, or run: gambler-bot"
    case ":$PATH:" in
        *":$HOME/.local/bin:"*) ;;
        *) info "The gambler-bot command works once you have logged out and back in." ;;
    esac
}

main "$@"
