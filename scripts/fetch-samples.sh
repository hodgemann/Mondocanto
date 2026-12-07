#!/usr/bin/env bash
# Fetches the recorded samples behind `mondocanto render --sound sampled` into samples/ (gitignored).
# The samples keep their own licences (see listening/SAMPLES.md); the repo code stays Apache-2.0.
#
# Prerequisites: git, ffmpeg, and a BitTorrent client (aria2c or transmission-cli) for the piano.
# Nothing here overwrites an existing file; re-running is safe and skips what is already present.
#
# Sources:
#   Piano    — Ivy Audio "Piano in 162" (Steinway B; free for personal and commercial use).
#              Official distribution is BitTorrent-only; the magnet is below. If you have no client,
#              download the zip yourself and place it at samples/piano162/Ivy Audio - Piano in 162 sfz.zip
#   Strings/Horn — VSCO-2-CE (CC0): https://github.com/sgossner/VSCO-2-CE
#   Bell     — VCSL Tubular Bells (CC0): https://github.com/sgossner/VCSL
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
S="$ROOT/samples"
mkdir -p "$S"

PIANO_MAGNET='magnet:?xt=urn:btih:4c1609b3098a309a32b6ce848dc3711b5182d9c9&dn=Ivy%20Audio%20-%20Piano%20in%20162%20sfz.zip'
PIANO_ZIP="$S/piano162/Ivy Audio - Piano in 162 sfz.zip"
PIANO_CLOSE="$S/piano162/Ivy Audio - Piano in 162 sfz/Piano in 162 Samples/Close"
PIANO_WAV_DIR="$PIANO_CLOSE/PedalOnClose"

# ---- strings, horn, upright fallback (CC0, git sparse checkout) ----
fetch_repo() { # url dest subdir...
  local url="$1" dest="$2"; shift 2
  if [ -d "$dest/.git" ]; then
    git -C "$dest" sparse-checkout set "$@"
  else
    mkdir -p "$(dirname "$dest")"
    git clone --filter=blob:none --sparse "$url" "$dest"
    git -C "$dest" sparse-checkout set "$@"
  fi
}

if [ ! -d "$S/vsco2ce/Strings" ]; then
  fetch_repo https://github.com/sgossner/VSCO-2-CE "$S/.staging/vsco2ce" \
    'Strings/Cello Section/susvib' 'Strings/Viola Section/susvib' 'Strings/Violin Section/susVib' \
    'Strings/Solo Violin/Arco Vib' 'Brass/F Horn/sus' 'Brass/F Horn/stac' 'Keys/Upright Nr1'
  mkdir -p "$S/vsco2ce"
  for d in Strings Brass Keys; do [ -d "$S/.staging/vsco2ce/$d" ] && mv "$S/.staging/vsco2ce/$d" "$S/vsco2ce/"; done
fi

if [ ! -d "$S/vcsl/Idiophones" ]; then
  fetch_repo https://github.com/sgossner/VCSL "$S/.staging/vcsl" \
    'Idiophones/Struck Idiophones/Tubular Bells 1' 'Idiophones/Struck Idiophones/Tubular Bells 2' \
    'Chordophones/Zithers/Upright Piano, Yamaha/Sustains' 'Chordophones/Zithers/Upright Piano, Yamaha/Releases'
  mkdir -p "$S/vcsl"
  for d in Idiophones Chordophones; do [ -d "$S/.staging/vcsl/$d" ] && mv "$S/.staging/vcsl/$d" "$S/vcsl/"; done
fi
rm -rf "$S/.staging"

# ---- piano (Piano in 162): torrent -> unzip pedal-on/off takes -> FLAC->WAV ----
# Pedal-on takes sustain the note; pedal-off takes carry the recorded damper fall. Both are converted.
if ! ls "$PIANO_WAV_DIR"/*.wav >/dev/null 2>&1 || ! ls "$PIANO_CLOSE/PedalOffClose"/*.wav >/dev/null 2>&1; then
  mkdir -p "$S/piano162"
  if [ ! -f "$PIANO_ZIP" ]; then
    if command -v aria2c >/dev/null 2>&1; then
      aria2c --seed-time=0 --dir "$S/piano162" "$PIANO_MAGNET"
    elif command -v transmission-cli >/dev/null 2>&1; then
      transmission-cli -w "$S/piano162" "$PIANO_MAGNET"
    else
      echo "error: no BitTorrent client (aria2c or transmission-cli) found." >&2
      echo "Download the Piano in 162 SFZ zip yourself and place it at:" >&2
      echo "  $PIANO_ZIP" >&2
      echo "Magnet: $PIANO_MAGNET" >&2
      exit 1
    fi
  fi
  unzip -o -q "$PIANO_ZIP" 'Ivy Audio - Piano in 162 sfz/IvyAudio-PianoIn162-Close.sfz' 'Ivy Audio - Piano in 162 sfz/Piano in 162 Samples/Close/PedalOnClose/*' 'Ivy Audio - Piano in 162 sfz/Piano in 162 Samples/Close/PedalOffClose/*' -d "$S/piano162"
  command -v ffmpeg >/dev/null 2>&1 || { echo "error: ffmpeg is required to convert the piano FLACs to WAV" >&2; exit 1; }
  for d in "$PIANO_CLOSE/PedalOnClose" "$PIANO_CLOSE/PedalOffClose"; do
    for f in "$d"/*.flac; do
      [ -e "$f" ] || continue
      out="${f%.flac}.wav"
      [ -e "$out" ] || ffmpeg -nostdin -v error -y -i "$f" -ac 1 -c:a pcm_s24le "$out"
      rm -f "$f"
    done
  done
fi

echo "samples ready in $S — render with: dotnet run --project src/Mondocanto.Cli -- render --out out.wav --sound sampled"