const apiBase = process.env.API_BASE_URL ?? "http://localhost:5297";
const mailpitBase = process.env.MAILPIT_BASE_URL ?? "http://localhost:8025";
const password = process.env.SEED_PASSWORD ?? "LocalDevOnly!123";

function assert(condition, message) {
  if (!condition) throw new Error(message);
}

async function api(path, options = {}) {
  const headers = { ...options.headers };
  if (options.token) headers.Authorization = `Bearer ${options.token}`;
  if (options.workspaceId) headers["X-Workspace-Id"] = options.workspaceId;
  if (options.cookie) headers.Cookie = options.cookie;
  if (options.body !== undefined) headers["Content-Type"] = "application/json";
  const response = await fetch(`${apiBase}${path}`, {
    method: options.method ?? "GET",
    headers,
    body: options.body === undefined ? undefined : JSON.stringify(options.body)
  });
  const text = await response.text();
  const payload = text ? JSON.parse(text) : null;
  if (options.expected !== undefined) {
    assert(response.status === options.expected, `${options.method ?? "GET"} ${path}: expected ${options.expected}, received ${response.status}. ${text}`);
  }
  return { response, payload };
}

function refreshCookie(response) {
  const cookie = response.headers.getSetCookie().find(value => value.startsWith("teamflow_refresh="));
  assert(cookie, "Login did not issue a refresh cookie.");
  return cookie.split(";", 1)[0];
}

async function waitForEmail(recipient, subjectFragment, since = new Date(0)) {
  const deadline = Date.now() + 20_000;
  while (Date.now() < deadline) {
    const response = await fetch(`${mailpitBase}/api/v1/messages?limit=50`);
    assert(response.ok, `Mailpit list failed with ${response.status}.`);
    const listing = await response.json();
    const candidates = listing.messages.filter(message =>
      message.To?.some(address => address.Address.toLowerCase() === recipient.toLowerCase()) &&
      message.Subject.includes(subjectFragment) &&
      new Date(message.Created) >= since);
    const newestFirst = candidates.sort((left, right) =>
      new Date(right.Created).getTime() - new Date(left.Created).getTime());
    for (const candidate of newestFirst) {
      const detailResponse = await fetch(`${mailpitBase}/api/v1/message/${candidate.ID}`);
      if (detailResponse.ok) return detailResponse.json();
    }
    await new Promise(resolve => setTimeout(resolve, 500));
  }
  throw new Error(`Timed out waiting for "${subjectFragment}" email to ${recipient}.`);
}

const health = await fetch(`${apiBase}/health/ready`);
assert(health.ok, "API readiness check failed.");

const aliceLogin = await api("/api/auth/login", {
  method: "POST",
  body: { email: "alice@teamflow.dev", password },
  expected: 200
});
const aliceToken = aliceLogin.payload.accessToken;
const workspaces = await api("/api/workspaces", { token: aliceToken, expected: 200 });
const acme = workspaces.payload.find(workspace => workspace.slug === "acme");
assert(acme, "Seeded Acme workspace was not found.");

const inviteEmail = `smoke-${Date.now()}@teamflow.test`;
const invitation = await api(`/api/workspaces/${acme.id}/invitations`, {
  method: "POST",
  token: aliceToken,
  workspaceId: acme.id,
  body: { email: inviteEmail, role: "Member" },
  expected: 200
});
const invitationEmail = await waitForEmail(inviteEmail, "Invitation to join Acme Delivery");
assert(invitationEmail.Text.includes("accept-invite?token="), "Invitation email has no acceptance link.");
assert(invitationEmail.Text.includes(invitation.payload.token), "Invitation email token does not match the API token.");

const resetRequestedAt = new Date(Date.now() - 1_000);
const forgot = await api("/api/auth/forgot-password", {
  method: "POST",
  body: { email: "alice@teamflow.dev" }
});
assert([200, 202].includes(forgot.response.status), `Password reset request failed with ${forgot.response.status}.`);
const resetEmail = await waitForEmail("alice@teamflow.dev", "Reset your TeamFlow password", resetRequestedAt);
assert(resetEmail.Text.includes("reset-password?email="), "Password reset email has no reset link.");
if (forgot.payload?.resetToken) {
  assert(resetEmail.Text.replace(/\s+/g, "").includes(encodeURIComponent(forgot.payload.resetToken)), "Password reset email token does not match the API token.");
}

const refreshLogin = await api("/api/auth/login", {
  method: "POST",
  body: { email: "alice@teamflow.dev", password },
  expected: 200
});
const originalCookie = refreshCookie(refreshLogin.response);
const rotated = await api("/api/auth/refresh", {
  method: "POST",
  cookie: originalCookie,
  expected: 200
});
const rotatedCookie = refreshCookie(rotated.response);
assert(rotatedCookie !== originalCookie, "Refresh token was not rotated.");
await api("/api/auth/refresh", { method: "POST", cookie: originalCookie, expected: 401 });
await api("/api/auth/refresh", { method: "POST", cookie: rotatedCookie, expected: 401 });
await api("/api/auth/login", {
  method: "POST",
  body: { email: "alice@teamflow.dev", password },
  expected: 200
});

const outsiderLogin = await api("/api/auth/login", {
  method: "POST",
  body: { email: "charlie@teamflow.dev", password },
  expected: 200
});
await api(`/api/workspaces/${acme.id}/members`, {
  token: outsiderLogin.payload.accessToken,
  workspaceId: acme.id,
  expected: 403
});

console.log("Smoke passed: health, tenant denial, invitation email, reset email, refresh rotation, and reuse revocation.");
