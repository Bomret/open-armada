#!/bin/sh
# Runs a play script under Movie Maker, from the repository root, and reuses the stored result when its inputs
# are unchanged:
#   sh tools/play-run.sh <stem> (--layout <file> | --map <map>) --fps <n> [--fresh] [--repro]
# --repro runs the repro check: one build, then a visible run into play-out/<stem>/ and a hidden run (--minimized)
# into play-out/.repro/<stem>/hidden/, compared by exit status and then file by file. It reads and writes no stored
# result and exits 0 on a match of two runs that exited 0, 8 on a match of two runs that exited 1, 5 on no match (a
# failed comparison included), 6 when the hidden run's window was never hidden, 7 when a run exited other than 0 or
# 1, and 3 on a failed build; its runs.log line ends in repro-match, repro-match-failing, repro-differ,
# repro-never-hidden, repro-run, or repro-build. A stem starting with a dot is a bad argument.
# The input hash covers the content and path of every tracked or untracked, not ignored file under src/ and
# scenes/, the project files (project.godot, OpenArmada.csproj, global.json, Directory.Build.props,
# Directory.Packages.props), the play script, the layout's content, the map name, the fps, the Godot version and
# the ARMADA_DIR path. A result is
# stored in play-out/.cache/<hash>/ only for exit status 0 or 1. Each call past the argument checks appends
# one line to play-out/runs.log. Bad arguments exit 2 and leave no trace. Calls for one stem run one at a time
# through the lock play-out/.lock-<stem>, which holds the owner's pid, created there exclusively: a call waits on a
# live owner, says so once on stderr, and takes over the lock of a dead one under the mutex
# play-out/.lock-<stem>.takeover. A lock
# still without a pid after 5 checks of a waiting call, one second apart, is a killed call's and is taken over the
# same way; a pid appearing or the lock being replaced restarts the count. An unwritable play-out/ exits 2. A
# run builds OpenArmada.csproj first; a failed build starts no Godot, stores nothing, and exits 3.
# PLAY_RUN_GODOT replaces the Godot binary (default godot-mono), PLAY_RUN_DOTNET the dotnet binary (default
# dotnet), PLAY_RUN_POLL the seconds between a waiting call's checks (default 1, so the grace of 5 checks follows
# it; a value that is no positive number exits 2).
set -u

usage() {
  echo "play-run.sh: $1" >&2
  echo "usage: sh tools/play-run.sh <stem> (--layout <file> | --map <map>) --fps <n> [--fresh] [--repro]" >&2
  exit 2
}

[ $# -ge 1 ] || usage "missing stem"
stem=$1
shift
# A stem starting with a dot could name the wrapper's own folders, play-out/.cache and play-out/.repro.
case "$stem" in
  "" | */* | *..* | -* | .*) usage "bad stem: $stem" ;;
esac

layout=
map=
fps=
fresh=
repro=
while [ $# -gt 0 ]; do
  case "$1" in
    --layout | --map | --fps)
      [ $# -ge 2 ] || usage "$1 needs a value"
      case "$1" in
        --layout) layout=$2 ;;
        --map) map=$2 ;;
        --fps) fps=$2 ;;
      esac
      shift 2
      ;;
    --fresh)
      fresh=1
      shift
      ;;
    --repro)
      [ -z "$repro" ] || usage "--repro given twice"
      repro=1
      shift
      ;;
    *) usage "unknown argument: $1" ;;
  esac
done

if [ -n "$layout" ] && [ -n "$map" ]; then
  usage "give --layout or --map, not both"
fi
[ -n "$layout" ] || [ -n "$map" ] || usage "give --layout or --map"
case "$fps" in
  "" | 0* | *[!0-9]*) usage "--fps needs a positive whole number" ;;
esac
script=play/$stem.play
[ -f "$script" ] || usage "no play script $script"
if [ -n "$layout" ] && [ ! -f "$layout" ]; then
  usage "no layout $layout"
fi
[ -n "${ARMADA_DIR:-}" ] || usage "set ARMADA_DIR to an Armada install"
poll=${PLAY_RUN_POLL:-1}
case "$poll" in
  *[!0-9.]* | *.*.* | .* | *.) usage "PLAY_RUN_POLL needs a positive number of seconds" ;;
  *[1-9]*) ;;
  *) usage "PLAY_RUN_POLL needs a positive number of seconds" ;;
esac
godot=${PLAY_RUN_GODOT:-godot-mono}
dotnet=${PLAY_RUN_DOTNET:-dotnet}
version=$("$godot" --version 2>/dev/null) || usage "cannot read the version of $godot"

# One call per stem at a time, locked before the hash so a waiting call hashes the inputs it runs on. The lock
# holds the owner's pid; a lock whose pid is dead is taken over. A call owns the lock once it creates the pid file
# under noclobber, which the shell opens with O_EXCL. mkdir alone does not decide it: uutils mkdir, the coreutils of
# Ubuntu 26.04, exits 0 for each of two calls that make one directory at the same moment. The takeover mutex is a
# file created the same way.
lock=play-out/.lock-$stem
waited=
pidless_checks=0
mark=$lock/waiter-$$
# Removes the lock off its path first: `rm -rf` empties a directory before it removes it, and a waiter's mark
# written in between would leave the lock behind.
drop_lock() {
  mv "$lock" "$lock.gone-$$" 2>/dev/null && rm -rf "$lock.gone-$$"
}
mkdir -p play-out 2>/dev/null
until mkdir "$lock" 2>/dev/null && (set -C && echo $$ >"$lock/pid") 2>/dev/null; do
  if [ ! -d play-out ] || [ ! -w play-out ]; then
    echo "play-run.sh: cannot write play-out/" >&2
    exit 2
  fi
  pid=$(cat "$lock/pid" 2>/dev/null)
  # A lock still without a pid after 5 checks of this call is a call killed before it wrote one. The call marks
  # the lock it counts with the file waiter-<its pid>; the count restarts when a pid appears or the lock lacks the
  # mark, as a lock replaced since does even where it reuses the inode of the one it replaced. The mark is written
  # through `true`, not `:`: a failed redirection on the special builtin `:` ends the shell, as it does when the
  # owner removes the lock between the read and the write.
  stale=
  if [ -n "$pid" ]; then
    pidless_checks=0
    kill -0 "$pid" 2>/dev/null || stale=1
  else
    if [ "$pidless_checks" -gt 0 ] && [ -e "$mark" ]; then
      pidless_checks=$((pidless_checks + 1))
    elif true 2>/dev/null >"$mark"; then
      pidless_checks=1
    else
      pidless_checks=0
    fi
    [ "$pidless_checks" -gt 5 ] && stale=1
  fi
  if [ -n "$stale" ]; then
    # Only the holder of the takeover mutex removes a lock, and only the lock it counted: after reading the pid
    # again, a lock with a dead pid, or a counted pid-less lock still holding this call's mark. A lock created since
    # is left, as a call that took over first may be about to write its pid.
    if (set -C && true >"$lock.takeover") 2>/dev/null; then
      pid=$(cat "$lock/pid" 2>/dev/null)
      if { [ -n "$pid" ] && ! kill -0 "$pid" 2>/dev/null; } || { [ -z "$pid" ] && [ "$pidless_checks" -gt 0 ] && [ -e "$mark" ]; }; then
        drop_lock
      fi
      rm -f "$lock.takeover"
      pidless_checks=0
      continue
    fi
  fi
  if [ -z "$waited" ]; then
    echo "play-run.sh: waiting on $lock (remove it if no run is live)" >&2
    waited=1
  fi
  sleep "$poll"
done
trap drop_lock EXIT
trap 'exit 130' INT TERM HUP

export LC_ALL=C
hash=$(
  {
    list=$(mktemp)
    git ls-files --cached --others --exclude-standard -- src scenes | sort -u | while IFS= read -r f; do
      [ -f "$f" ] && printf '%s\n' "$f"
    done >"$list"
    [ -s "$list" ] && git hash-object --stdin-paths <"$list" | paste -d ' ' "$list" -
    rm -f "$list"
    for f in project.godot OpenArmada.csproj global.json Directory.Build.props Directory.Packages.props; do
      if [ -f "$f" ]; then echo "$f $(git hash-object -- "$f")"; else echo "$f missing"; fi
    done
    echo "script $(git hash-object -- "$script")"
    if [ -n "$layout" ]; then echo "layout $(git hash-object -- "$layout")"; else echo "map $map"; fi
    echo "fps $fps"
    echo "godot $version"
    echo "armada $ARMADA_DIR"
  } | git hash-object --stdin
)

out=play-out/$stem
cache=play-out/.cache
entry=$cache/$hash
if [ -n "$layout" ]; then target="layout=$layout"; else target="map=$map"; fi

# Runs the play script under Movie Maker into the folder $1; further arguments go after the script's own.
play_godot() {
  dir=$1
  shift
  if [ -n "$layout" ]; then
    "$godot" --path . --write-movie "$dir/frame.png" --fixed-fps "$fps" -- --game "$ARMADA_DIR" --layout "$layout" --play "$script" "$@"
  else
    "$godot" --path . --write-movie "$dir/frame.png" --fixed-fps "$fps" -- --game "$ARMADA_DIR" --map "$map" --play "$script" "$@"
  fi
}

# The first difference between the visible run ($out, exit $visible) and the hidden run ($hidden, exit
# $hidden_status): the exit statuses, then the first line of `diff -rq` over the two folders, nested folders
# included; empty when none. A diff that fails (exit 2 or more) is a difference, named by its status and its
# first message, so a comparison that never ran is never a match.
first_difference() {
  if [ "$visible" != "$hidden_status" ]; then
    echo "exit status $visible and $hidden_status"
    return
  fi
  differences=$(diff -rq "$out" "$hidden" 2>&1)
  rc=$?
  if [ "$rc" -gt 1 ]; then
    echo "diff -rq exited $rc: $(printf '%s\n' "$differences" | head -n 1)"
  else
    printf '%s\n' "$differences" | head -n 1
  fi
}

rm -rf "$out"
mkdir -p "$out"
if [ -n "$repro" ]; then
  # The repro check: one build, then a visible and a hidden run that differ only in --minimized and the output
  # folder, compared file by file. It neither reads nor writes the stored results.
  hidden=play-out/.repro/$stem/hidden
  rm -rf "$hidden"
  mkdir -p "$hidden"
  log=$(mktemp)
  hidden_log=$(mktemp)
  if ! "$dotnet" build OpenArmada.csproj >"$log" 2>&1; then
    cat "$log"
    how=repro-build
    status=3
  else
    play_godot "$out" >"$log" 2>&1
    visible=$?
    echo "play-run.sh: visible run"
    cat "$log"
    play_godot "$hidden" --minimized >"$hidden_log" 2>&1
    hidden_status=$?
    echo "play-run.sh: hidden run"
    cat "$hidden_log"
    echo "repro: visible run exit $visible, hidden run exit $hidden_status"
    if [ "$visible" -gt 1 ] || [ "$hidden_status" -gt 1 ]; then
      echo "repro: no comparison: a run did not end with exit 0 or 1"
      how=repro-run
      status=7
    elif grep -q 'the window was never hidden' "$hidden_log"; then
      echo "repro: no comparison: the hidden run's window was never hidden"
      how=repro-never-hidden
      status=6
    else
      difference=$(first_difference)
      if [ -n "$difference" ]; then
        echo "repro: no match: $difference"
        how=repro-differ
        status=5
      elif [ "$visible" = 1 ]; then
        # Two runs that both failed and match prove the failure stable, never a passing run.
        echo "repro: failing match: both runs exited 1 and their output matches"
        how=repro-match-failing
        status=8
      else
        echo "repro: match"
        how=repro-match
        status=0
      fi
    fi
  fi
  rm -f "$log" "$hidden_log"
elif [ -z "$fresh" ] && [ -f "$entry/status" ]; then
  how=reused
  cp -R "$entry/out/." "$out/"
  echo "play-run.sh: reused $hash"
  cat "$entry/summary"
  status=$(cat "$entry/status")
else
  how=run
  log=$(mktemp)
  # Godot does not build C# itself: on a missing or stale build it runs old code, or none and waits on an open
  # window, and closing that window exits 0.
  if ! "$dotnet" build OpenArmada.csproj >"$log" 2>&1; then
    how=build
    status=3
  else
    play_godot "$out" >"$log" 2>&1
    status=$?
  fi
  cat "$log"
  if [ "$status" -le 1 ]; then
    mkdir -p "$cache"
    tmp=$(mktemp -d "$cache/tmp.XXXXXX")
    mkdir "$tmp/out"
    for f in "$out"/*; do
      [ -e "$f" ] || continue
      case "${f##*/}" in
        frame[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9].png) ;;
        *) cp -R "$f" "$tmp/out/" ;;
      esac
    done
    grep -E 'WARN|ERROR' "$log" >"$tmp/summary"
    echo "$status" >"$tmp/status"
    # Move a replaced entry aside first so the rename never lands inside an existing entry.
    [ -d "$entry" ] && mv "$entry" "$tmp.old"
    mv "$tmp" "$entry" && rm -rf "$tmp.old"
  fi
  rm -f "$log"
fi

head=$(git rev-parse HEAD 2>/dev/null || echo none)
if [ -n "$(git status --porcelain)" ]; then dirty=dirty; else dirty=clean; fi
printf '%s\t%s\t%s\t%s\t%s\t%s\tfps=%s\texit=%s\t%s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$hash" "$head" "$dirty" \
  "$stem" "$target" "$fps" "$status" "$how" >>play-out/runs.log
exit "$status"
