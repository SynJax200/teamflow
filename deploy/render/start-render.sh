#!/usr/bin/env bash
set -uo pipefail

if [ -n "${TEAMFLOW_GRPC_API_KEY:-}" ]; then
    export Grpc__ApiKey="$TEAMFLOW_GRPC_API_KEY"
    export GrpcNotifications__ApiKey="$TEAMFLOW_GRPC_API_KEY"
fi

notification_key="${Grpc__ApiKey:-}"
api_notification_key="${GrpcNotifications__ApiKey:-}"
if [ "${#notification_key}" -lt 32 ] || [ "${#api_notification_key}" -lt 32 ] || [ "$notification_key" != "$api_notification_key" ]; then
    echo "TEAMFLOW_GRPC_API_KEY must contain at least 32 characters." >&2
    exit 1
fi
if [ -z "${Smtp__Host:-}" ] || [ -z "${Smtp__From:-}" ]; then
    echo "Smtp__Host and Smtp__From are required." >&2
    exit 1
fi
if { [ -n "${Smtp__Username:-}" ] && [ -z "${Smtp__Password:-}" ]; } || \
   { [ -z "${Smtp__Username:-}" ] && [ -n "${Smtp__Password:-}" ]; }; then
    echo "Smtp__Username and Smtp__Password must both be set or both be empty." >&2
    exit 1
fi
port="${PORT:-8080}"
if ! [[ "$port" =~ ^[0-9]+$ ]] || (( port < 1 || port > 65535 )); then
    echo "PORT must be an integer between 1 and 65535." >&2
    exit 1
fi

mkdir -p /tmp/teamflow-nginx
envsubst '${PORT} ${API_UPSTREAM}' < /app/nginx.conf.template > /tmp/teamflow-nginx/nginx.conf

(
    cd /app/notifications
    ASPNETCORE_URLS=http://127.0.0.1:8081 dotnet TeamFlow.Notifications.dll
) &
notification_pid=$!

(
    cd /app/api
    ASPNETCORE_URLS=http://127.0.0.1:8080 dotnet TeamFlow.Api.dll
) &
api_pid=$!

nginx -p /tmp/teamflow-nginx/ -c /tmp/teamflow-nginx/nginx.conf -g 'daemon off;' &
nginx_pid=$!

shutdown_complete=false
signal_received=false

shutdown() {
    if [ "$shutdown_complete" = true ]; then
        return
    fi
    shutdown_complete=true
    kill -TERM "$nginx_pid" "$api_pid" "$notification_pid" 2>/dev/null || true
    wait "$nginx_pid" "$api_pid" "$notification_pid" 2>/dev/null || true
}

handle_signal() {
    signal_received=true
    shutdown
}

trap handle_signal TERM INT
wait -n "$nginx_pid" "$api_pid" "$notification_pid"
status=$?
shutdown
if [ "$signal_received" = true ]; then
    exit 0
fi
exit "$status"
