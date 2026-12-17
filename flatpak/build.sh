#!/bin/bash
# Called by build.ps1 in WSL: build.sh <build folder> <website flatpak folder> <signing key>
set -e
id=com.zetsukae.Launcher
stage=$1 site=$2 key=$3
address=${ADDRESS:-https://zetsukae.com/flatpak}
flathub=https://dl.flathub.org/repo/flathub.flatpakrepo
work=$HOME/.cache/zetsukae-flatpak
rm -rf "$work/in" "$work/build" "$work/repo"
mkdir -p "$work" "$site"
cp -r "$stage" "$work/in"
cd "$work"

# Temporary keyring, deleted on exit.
export GNUPGHOME=$(mktemp -d)
trap 'gpgconf --kill all; rm -rf "$GNUPGHOME"' EXIT
gpg --batch --quiet --import "$key" 2>/dev/null
signer=$(gpg --batch --list-secret-keys --with-colons 2>/dev/null | awk -F: '/^fpr/ { print $10; exit }')
gpg --batch --export "$signer" > public.gpg

desktop-file-validate "in/files/$id.desktop"
appstreamcli validate --no-net "in/files/$id.metainfo.xml"

# Build on top of the published repo so users only download what changed.
# Git drops empty folders, but ostree needs them.
if [ -d "$site/repo" ]; then
    cp -r "$site/repo" repo
    mkdir -p repo/{extensions,objects,state,tmp/cache} repo/refs/{heads,mirrors,remotes}
fi
flatpak-builder --force-clean --disable-rofiles-fuse --install-deps-from=flathub --default-branch=stable \
    --state-dir="$work/state" --gpg-sign="$signer" --gpg-homedir="$GNUPGHOME" --repo=repo build "in/$id.yml"
flatpak build-update-repo --title='Zetsukae' --homepage=https://zetsukae.com/launcher.html --default-branch=stable \
    --gpg-sign="$signer" --gpg-homedir="$GNUPGHOME" --prune --prune-depth=1 repo
flatpak build-bundle repo ZetsukaeLauncher.flatpak "$id" stable --runtime-repo=$flathub \
    --repo-url="$address/repo/" --gpg-keys=public.gpg --gpg-sign="$signer" --gpg-homedir="$GNUPGHOME"

rm -rf repo/tmp "$site/repo"
cp -r repo "$site/repo"
cat > "$site/zetsukae-launcher.flatpakref" <<REF
[Flatpak Ref]
Name=$id
Branch=stable
Title=Zetsukae Launcher
Url=$address/repo/
SuggestRemoteName=zetsukae
Homepage=https://zetsukae.com/launcher.html
IsRuntime=false
RuntimeRepo=$flathub
GPGKey=$(base64 -w0 public.gpg)
REF
cp ZetsukaeLauncher.flatpak "$stage/"
