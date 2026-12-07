#!/bin/sh
# Starts InterviewPractice in Docker. The site (the web service) starts as root only to settle the work folder,
# then runs as the folder's owner, so the files it writes stay yours. When Docker created the folder (it didn't
# exist yet), it belongs to root: then it's given to the app's user. Everything else, such as the runner that
# runs your code, starts as the app's user and never as root.
set -e
if [ "$(id -u)" = 0 ] && [ -d /work ]; then
  owner=$(stat -c %u /work)
  group=$(stat -c %g /work)
  if [ "$owner" = 0 ]; then
    # On Windows and macOS the folder may only look like root's; changing it there does nothing, and it's writable.
    chown "$APP_UID:$APP_UID" /work 2>/dev/null || true
    owner=$APP_UID
    group=$APP_UID
  fi
  export HOME=/tmp
  exec setpriv --reuid="$owner" --regid="$group" --clear-groups dotnet /app/InterviewPractice.dll "$@"
fi
exec dotnet /app/InterviewPractice.dll "$@"
