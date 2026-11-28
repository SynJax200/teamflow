import assert from "node:assert/strict";
import http2 from "node:http2";

const grpcUrl = new URL(process.env.GRPC_BASE_URL ?? "http://localhost:5270");
const mailpitUrl = process.env.MAILPIT_BASE_URL ?? "http://localhost:8025";
const apiKey = process.env.NOTIFICATION_GRPC_API_KEY ?? "teamflow-local-notification-service-key-2026-only";
const recipient = `grpc-smoke-${Date.now()}@teamflow.test`;
const subject = "TeamFlow gRPC security smoke";

function varint(value) {
  const bytes = [];
  while (value > 0x7f) {
    bytes.push((value & 0x7f) | 0x80);
    value >>>= 7;
  }
  bytes.push(value);
  return Buffer.from(bytes);
}

function stringField(fieldNumber, value) {
  const bytes = Buffer.from(value);
  return Buffer.concat([varint((fieldNumber << 3) | 2), varint(bytes.length), bytes]);
}

function requestFrame() {
  const payload = Buffer.concat([
    stringField(1, recipient),
    stringField(2, subject),
    stringField(3, "Authenticated gRPC delivery verified.")
  ]);
  const header = Buffer.alloc(5);
  header.writeUInt32BE(payload.length, 1);
  return Buffer.concat([header, payload]);
}

function send(providedKey) {
  return new Promise((resolve, reject) => {
    const session = http2.connect(grpcUrl.origin);
    const headers = {
      ":method": "POST",
      ":path": "/teamflow.email.v1.EmailService/Send",
      "content-type": "application/grpc",
      "te": "trailers"
    };
    if (providedKey !== undefined) headers["x-teamflow-api-key"] = providedKey;
    const request = session.request(headers);
    let body = Buffer.alloc(0);
    let trailers = {};
    request.on("response", responseHeaders => {
      trailers = responseHeaders;
    });
    request.on("data", chunk => {
      body = Buffer.concat([body, chunk]);
    });
    request.on("trailers", values => {
      trailers = { ...trailers, ...values };
    });
    request.on("error", reject);
    request.on("end", () => {
      session.close();
      resolve({ status: trailers["grpc-status"], body });
    });
    request.setTimeout(10_000, () => request.destroy(new Error("gRPC request timed out.")));
    request.end(requestFrame());
  });
}

async function waitForEmail() {
  const deadline = Date.now() + 20_000;
  while (Date.now() < deadline) {
    const response = await fetch(`${mailpitUrl}/api/v1/messages?limit=50`);
    assert(response.ok, `Mailpit list failed with ${response.status}.`);
    const listing = await response.json();
    const match = listing.messages.find(message =>
      message.To?.some(address => address.Address.toLowerCase() === recipient.toLowerCase()) &&
      message.Subject === subject);
    if (match) return match;
    await new Promise(resolve => setTimeout(resolve, 500));
  }
  throw new Error(`Timed out waiting for gRPC email to ${recipient}.`);
}

const missing = await send(undefined);
assert.equal(missing.status, "16", "Missing API key must produce gRPC Unauthenticated (16).");
const invalid = await send("invalid-key");
assert.equal(invalid.status, "16", "Invalid API key must produce gRPC Unauthenticated (16).");
const valid = await send(apiKey);
assert.equal(valid.status, "0", `Valid API key failed with gRPC status ${valid.status}.`);
await waitForEmail();
console.log("gRPC smoke passed: missing/invalid keys rejected; authenticated email delivered to Mailpit.");
