#!/bin/bash
# The sandbox ends with its first process, so wait here until the game is closed too.
/app/lib/zetsukae-launcher/ZetsukaeLauncher "$@"
code=$?
while :; do
    playing=
    for process in /proc/[0-9]*; do
        # Games are installed in our data folder.
        case "$(readlink "$process/exe" 2>/dev/null)" in
            "$XDG_DATA_HOME"/*) playing=1; break ;;
        esac
    done
    [ -n "$playing" ] || exit $code
    sleep 2
done
