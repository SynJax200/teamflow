#!/usr/bin/env bash
set -uo pipefail

notification_key="${Grpc__ApiKey:-}"
api_notification_key="${GrpcNotifications__ApiKey:-}"
if [ "${#notification_key}" -lt 32 ] || [ "${#api_notification_key}" -lt 32 ] || [ "$notification_key" != "$api_notification_key" ]; then
    echo "Grpc__ApiKey and GrpcNotifications__ApiKey must be matching secrets of at least 32 characters." >&2
    exit 1
fi
if [ -z "${Smtp__Host:-}" ] || [ -z "${Smtp__From:-}" ]; then
    echo "Smtp__Host and Smtp__From are required." >&2
    exit 1
fi

if [ "$(id -u)" -eq 0 ]; then
    mkdir -p /app/storage/uploads /app/storage/dp-keys
    chown -R app:app /app/storage
    exec gosu app "$0" "$@"
fi

(
    cd /app/notifications
    ASPNETCORE_URLS=http://127.0.0.1:8081 dotnet TeamFlow.Notifications.dll
) &
notification_pid=$!

(
    cd /app/api
    ASPNETCORE_URLS="http://+:${PORT:-8080}" dotnet TeamFlow.Api.dll
) &
api_pid=$!

shutdown_complete=false
signal_received=false

shutdown() {
    if [ "$shutdown_complete" = true ]; then
        return
    fi
    shutdown_complete=true
    kill -TERM "$api_pid" "$notification_pid" 2>/dev/null || true
    wait "$api_pid" "$notification_pid" 2>/dev/null || true
}

handle_signal() {
    signal_received=true
    shutdown
}

trap handle_signal TERM INT
wait -n "$api_pid" "$notification_pid"
status=$?
shutdown
if [ "$signal_received" = true ]; then
    exit 0
fi
exit "$status"
