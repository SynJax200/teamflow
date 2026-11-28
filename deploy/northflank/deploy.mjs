import { randomBytes } from "node:crypto";
import { existsSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";
import { setTimeout as delay } from "node:timers/promises";

const here = dirname(fileURLToPath(import.meta.url));
const args = new Set(process.argv.slice(2));
const apply = args.has("--apply");
let secrets = [];

if (args.has("--help") || args.size > 1 || [...args].some((arg) => !["--apply", "--help"].includes(arg))) {
  console.log("Usage: node deploy/northflank/deploy.mjs [--apply]");
  console.log("Dry-run is the default. Apply also requires CONFIRM_APPLY=TEAMFLOW_DEPLOY.");
  process.exit(args.has("--help") ? 0 : 1);
}

if (apply && process.env.CONFIRM_APPLY !== "TEAMFLOW_DEPLOY") {
  fail("Apply refused. Set CONFIRM_APPLY=TEAMFLOW_DEPLOY after reviewing the dry-run.");
}

const env = process.env;
const value = (name, fallback) => env[name]?.trim() || fallback;
const required = (name, dryRunValue) => {
  const result = env[name]?.trim();
  if (result) return result;
  if (!apply) return dryRunValue;
  fail(`${name} is required for apply.`);
};

const positiveInteger = (name, fallback) => {
  const raw = value(name, String(fallback));
  if (!/^\d+$/.test(raw) || Number(raw) < 1) fail(`${name} must be a positive integer.`);
  return Number(raw);
};

const booleanValue = (name, fallback) => {
  const raw = value(name, String(fallback)).toLowerCase();
  if (!["true", "false"].includes(raw)) fail(`${name} must be true or false.`);
  return raw === "true";
};

const jwtKey = env.JWT_SIGNING_KEY?.trim() || (apply ? randomBytes(48).toString("base64url") : "<generated-at-apply>");
const grpcKey = env.GRPC_API_KEY?.trim() || (apply ? randomBytes(32).toString("base64url") : "<generated-at-apply>");
if (apply && jwtKey.length < 32) fail("JWT_SIGNING_KEY must contain at least 32 characters.");
if (apply && grpcKey.length < 32) fail("GRPC_API_KEY must contain at least 32 characters.");

const variables = {
  NF_API_PLAN: value("NF_API_PLAN", "nf-compute-50"),
  NF_WEB_PLAN: value("NF_WEB_PLAN", "nf-compute-10"),
  NF_POSTGRES_PLAN: value("NF_POSTGRES_PLAN", "nf-compute-10"),
  NF_BUILD_PLAN: value("NF_BUILD_PLAN", "nf-compute-400-16"),
  NF_POSTGRES_STORAGE_MB: positiveInteger("NF_POSTGRES_STORAGE_MB", 5120),
  NF_VOLUME_SIZE_MB: positiveInteger("NF_VOLUME_SIZE_MB", 2048),
  GIT_REPOSITORY_URL: required("GIT_REPOSITORY_URL", "https://github.com/example/teamflow.git"),
  GIT_PROJECT_TYPE: value("GIT_PROJECT_TYPE", "github"),
  GIT_BRANCH: value("GIT_BRANCH", "main"),
  API_UPSTREAM: "<derived-from-api-vpc-dns>",
  JWT_SIGNING_KEY: jwtKey,
  GRPC_API_KEY: grpcKey,
  SMTP_HOST: required("SMTP_HOST", "smtp.example.invalid"),
  SMTP_PORT: positiveInteger("SMTP_PORT", 2525),
  SMTP_USE_STARTTLS: booleanValue("SMTP_USE_STARTTLS", true),
  SMTP_USERNAME: required("SMTP_USERNAME", "<required>"),
  SMTP_PASSWORD: required("SMTP_PASSWORD", "<required>"),
  SMTP_FROM: required("SMTP_FROM", "no-reply@example.invalid")
};
if (variables.SMTP_PORT > 65535) fail("SMTP_PORT must be between 1 and 65535.");
try {
  const repository = new URL(variables.GIT_REPOSITORY_URL);
  if (!['http:', 'https:'].includes(repository.protocol) || !repository.hostname) throw new Error();
} catch {
  fail("GIT_REPOSITORY_URL must be an absolute HTTP(S) repository URL.");
}
if (!['bitbucket', 'gitlab', 'github', 'self-hosted', 'azure', 'origin'].includes(variables.GIT_PROJECT_TYPE)) {
  fail("GIT_PROJECT_TYPE must be bitbucket, gitlab, github, self-hosted, azure, or origin.");
}
const verifyTimeoutSeconds = positiveInteger("NF_VERIFY_TIMEOUT_SECONDS", 1200);

const templates = {};
for (const name of ["project", "postgres", "volume", "secret", "api-service", "web-service"]) {
  const suffix = name.endsWith("service") || name === "secret" ? ".template.json" : ".json";
  templates[name] = JSON.parse(readFileSync(join(here, `${name}${suffix}`), "utf8"));
}

function render(input, vars) {
  if (typeof input === "string") {
    const exact = input.match(/^\{\{([A-Z0-9_]+)\}\}$/);
    if (exact) {
      if (!(exact[1] in vars)) fail(`Missing template value ${exact[1]}.`);
      return vars[exact[1]];
    }
    return input.replace(/\{\{([A-Z0-9_]+)\}\}/g, (_, key) => {
      if (!(key in vars)) fail(`Missing template value ${key}.`);
      return String(vars[key]);
    });
  }
  if (Array.isArray(input)) return input.map((item) => render(item, vars));
  if (input && typeof input === "object") {
    return Object.fromEntries(Object.entries(input).map(([key, item]) => [key, render(item, vars)]));
  }
  return input;
}

const payloads = {
  project: render(templates.project, variables),
  postgres: render(templates.postgres, variables),
  volume: render(templates.volume, variables),
  secret: render(templates.secret, variables),
  api: render(templates["api-service"], variables),
  web: render(templates["web-service"], variables)
};

for (const [key, item] of Object.entries(payloads.secret.secrets.variables)) {
  payloads.secret.secrets.variables[key] = String(item);
}

if (!Number.isInteger(payloads.postgres.billing.storage)) fail("PostgreSQL storage was not rendered as a number.");
if (!Number.isInteger(payloads.volume.spec.storageSize)) fail("Volume storage was not rendered as a number.");
if (![payloads.api, payloads.web, payloads.secret].every((payload) => !JSON.stringify(payload).includes("{{"))) {
  fail("A payload still contains an unresolved template value.");
}

const projectId = env.NF_PROJECT_ID?.trim() || null;
if (!apply) {
  const safePayloads = sanitize(payloads, secretValues());
  safePayloads.api.runtimeEnvironment.Web__BaseUrl = "<derived-from-web-public-dns>";
  safePayloads.api.runtimeEnvironment.Cors__AllowedOrigins__0 = "<derived-from-web-public-dns>";
  console.log(JSON.stringify({
    mode: "dry-run",
    project: projectId ? { id: projectId, create: false } : { create: true, spec: safePayloads.project },
    creationOrder: projectId
      ? ["teamflow-postgres", "teamflow-storage", "teamflow-runtime", "teamflow-api", "teamflow-web"]
      : ["TeamFlow Enterprise", "teamflow-postgres", "teamflow-storage", "teamflow-runtime", "teamflow-api", "teamflow-web"],
    payloads: {
      postgres: safePayloads.postgres,
      volume: safePayloads.volume,
      secret: safePayloads.secret,
      api: safePayloads.api,
      web: safePayloads.web
    },
    afterCreation: [
      "Read API VPC DNS and web public DNS from Northflank.",
      "Set API_UPSTREAM, Web__BaseUrl, and Cors__AllowedOrigins__0.",
      `Poll https://<web-domain>/health/ready and / for up to ${verifyTimeoutSeconds} seconds.`
    ]
  }, null, 2));
  process.exit(0);
}

const npmCli = process.env.APPDATA
  ? join(process.env.APPDATA, "npm", "node_modules", "@northflank", "cli", "dist", "cli.js")
  : null;
const configuredCli = env.NORTHFLANK_CLI_JS?.trim();
const bundledCli = process.platform === "win32" && npmCli && existsSync(npmCli) ? npmCli : null;
const cliEntry = configuredCli || bundledCli;
const cliExecutable = cliEntry ? process.execPath : "northflank";
secrets = secretValues();

function secretValues() {
  return [jwtKey, grpcKey, variables.SMTP_USERNAME, variables.SMTP_PASSWORD]
    .filter((item) => item && !["<required>", "<generated-at-apply>"].includes(item));
}

function sanitize(input, values) {
  if (typeof input === "string") {
    let result = input.replace(/(https?:\/\/)[^/@\s]+:[^/@\s]+@/gi, "$1<credentials>@");
    for (const secret of values) {
      if (secret.length >= 4) result = result.split(secret).join("<redacted>");
    }
    return result;
  }
  if (Array.isArray(input)) return input.map((item) => sanitize(item, values));
  if (input && typeof input === "object") {
    return Object.fromEntries(Object.entries(input).map(([key, item]) => [key, sanitize(item, values)]));
  }
  return input;
}

function runCli(argumentsList, input, operation) {
  const cliArgs = cliEntry ? [cliEntry, ...argumentsList] : argumentsList;
  const result = spawnSync(cliExecutable, cliArgs, {
    encoding: "utf8",
    shell: false,
    timeout: 180_000,
    maxBuffer: 10 * 1024 * 1024
  });
  if (result.error || result.status !== 0) {
    const detail = sanitize(`${result.error?.message || ""}\n${result.stderr || ""}\n${result.stdout || ""}`, secrets).trim();
    fail(`${operation} failed${result.status === null ? "" : ` (exit ${result.status})`}.${detail ? ` ${detail.slice(-1200)}` : ""} Inspect Northflank before rerunning.`);
  }
  const text = result.stdout.trim();
  let parsed;
  try {
    parsed = JSON.parse(text);
  } catch {
    try {
      parsed = JSON.parse(text.slice(text.indexOf("{"), text.lastIndexOf("}") + 1));
    } catch {
      fail(`${operation} returned an unrecognized response. Do not rerun until the Northflank resource state is checked.`);
    }
  }
  if (parsed?.success === false || parsed?.error) {
    fail(`${operation} was not confirmed by Northflank. Inspect the resource state before rerunning.`);
  }
  return parsed;
}

function withProject(argumentsList) {
  return [...argumentsList, "--project", resolvedProjectId, "--quiet", "--output", "json", "--noDefaults"];
}

function collection(payload, key) {
  if (Array.isArray(payload)) return payload;
  if (Array.isArray(payload?.[key])) return payload[key];
  if (Array.isArray(payload?.data?.[key])) return payload.data[key];
  if (Array.isArray(payload?.data)) return payload.data;
  fail(`Northflank returned an unrecognized ${key} list. Check account state before rerunning.`);
}

function refuseDuplicate(kind, resources, name) {
  const duplicate = resources.find((resource) =>
    resource && (resource.id === name || String(resource.name || "").toLowerCase() === name.toLowerCase()));
  if (duplicate) fail(`Refusing to create duplicate ${kind} ${name}. Existing resource ${duplicate.id || duplicate.name} was left unchanged.`);
}

function resourceId(payload, kind, fallback) {
  const candidate = payload?.data?.id ?? payload?.id ?? payload?.[kind]?.id ?? payload?.data?.[kind]?.id;
  if (typeof candidate === "string" && candidate.trim()) return candidate.trim();
  if (payload?.data?.name === fallback || payload?.name === fallback) return fallback;
  return fallback;
}

function unwrap(payload) {
  return payload?.data && typeof payload.data === "object" && !Array.isArray(payload.data) ? payload.data : payload;
}

function servicePorts(serviceId) {
  const response = runCli(withProject(["get", "service", "ports", "--service", serviceId]), null, `Reading ${serviceId} ports`);
  const data = unwrap(response);
  const ports = Array.isArray(data) ? data : data?.ports;
  if (!Array.isArray(ports)) fail(`Northflank returned no usable port list for ${serviceId}. Check the service before rerunning.`);
  return ports;
}

function requireVpcDns(ports, serviceId) {
  const port = ports.find((item) => item.internalPort === 8080) || ports[0];
  const dns = port?.vpcDns?.trim();
  if (!dns) fail(`Northflank did not return a VPC DNS name for ${serviceId}. Do not guess it; inspect the service ports.`);
  return dns.replace(/^https?:\/\//, "").replace(/\/$/, "");
}

function upstreamFromVpcDns(dns) {
  return /:\d+$/.test(dns) ? `http://${dns}` : `http://${dns}:8080`;
}

function publicWebOrigin(ports) {
  const port = ports.find((item) => item.public) || ports[0];
  const domains = Array.isArray(port?.domains) ? port.domains : [];
  const domain = String(port?.dns || domains
    .map((item) => String(typeof item === "string" ? item : item.name || "").trim())
    .find((name) => name && !name.includes("*")) || "").trim();
  if (!domain) fail("Northflank did not return a public web domain. Inspect the web service ports before rerunning.");
  return `https://${domain.replace(/^https?:\/\//, "").replace(/\/$/, "")}`;
}

async function verifyPublic(origin, timeoutSeconds) {
  const deadline = Date.now() + timeoutSeconds * 1000;
  let lastError = "not checked";
  while (Date.now() < deadline) {
    let passed = true;
    for (const path of ["/health/ready", "/"]) {
      try {
        const response = await fetch(`${origin}${path}`, {
          redirect: "follow",
          signal: AbortSignal.timeout(15_000),
          headers: { "User-Agent": "TeamFlow-deployment-verifier" }
        });
        const body = path === "/health/ready" ? (await response.text()).trim() : "";
        const ready = body === "Healthy" || body.includes('"status":"Healthy"') || body.includes('"status": "Healthy"');
        if (!response.ok || (path === "/health/ready" && !ready)) {
          lastError = `${path} returned HTTP ${response.status}${body ? ` (${body.slice(0, 120)})` : ""}`;
          passed = false;
          break;
        }
        if (path === "/") {
          const contentType = response.headers.get("content-type") || "";
          if (!contentType.includes("text/html")) {
            lastError = `/ returned ${contentType || "no content type"}`;
            passed = false;
            break;
          }
        }
      } catch (error) {
        lastError = `${path}: ${error.name}`;
        passed = false;
        break;
      }
    }
    if (passed) {
      console.log(`Public HTTPS verification passed: ${origin}/health/ready and ${origin}/`);
      return;
    }
    console.log(`Waiting for public rollout (${Math.max(0, Math.ceil((deadline - Date.now()) / 1000))}s remaining): ${lastError}`);
    await delay(Math.min(10_000, Math.max(1000, deadline - Date.now())));
  }
  fail(`Public verification timed out: ${lastError}. Resources may still exist; inspect Northflank rather than rerunning creation.`);
}

let resolvedProjectId = projectId;
try {
  if (!resolvedProjectId) {
    const projects = runCli(["list", "projects", "--loadAll", "--quiet", "--output", "json", "--noDefaults"], null, "Listing projects");
    refuseDuplicate("project", collection(projects, "projects"), payloads.project.name);
    const created = runCli(["create", "project", "--input", JSON.stringify(payloads.project), "--quiet", "--output", "json", "--noDefaults"], null, "Creating project");
    const projectSlug = payloads.project.name.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "");
    resolvedProjectId = resourceId(created, "project", projectSlug);
    console.log(`Created project ${resolvedProjectId}.`);
  } else {
    console.log(`Using existing project ${resolvedProjectId}.`);
  }

  const duplicateChecks = [
    ["addons", "addons", payloads.postgres.name],
    ["volumes", "volumes", payloads.volume.name],
    ["secrets", "secrets", payloads.secret.name],
    ["services", "services", payloads.api.name],
    ["services", "services", payloads.web.name]
  ];
  for (const [command, key, name] of duplicateChecks) {
    const response = runCli(withProject(["list", command, "--loadAll"]), null, `Listing ${command}`);
    refuseDuplicate(command, collection(response, key), name);
  }
  console.log("Duplicate check passed; no existing TeamFlow resources were modified.");

  runCli(withProject(["create", "addon", "--input", JSON.stringify(payloads.postgres)]), null, "Creating PostgreSQL addon");
  console.log("Created PostgreSQL addon teamflow-postgres.");
  runCli(withProject(["create", "volume", "--input", JSON.stringify(payloads.volume)]), null, "Creating persistent volume");
  console.log("Created persistent volume teamflow-storage.");
  runCli(withProject(["create", "secret", "--input", JSON.stringify(payloads.secret)]), null, "Creating API-only secret group");
  console.log("Created API-only secret group teamflow-runtime; secret values were not logged.");

  const apiCreated = runCli(withProject(["create", "service", "combined", "--input", JSON.stringify(payloads.api)]), null, "Creating API service");
  const apiId = resourceId(apiCreated, "service", payloads.api.name);
  console.log(`Created API composite service ${apiId}.`);
  const apiPorts = servicePorts(apiId);
  const apiUpstream = upstreamFromVpcDns(requireVpcDns(apiPorts, apiId));
  payloads.web.runtimeEnvironment.API_UPSTREAM = apiUpstream;
  console.log(`Using Northflank-reported API VPC upstream ${apiUpstream}.`);

  const webCreated = runCli(withProject(["create", "service", "combined", "--input", JSON.stringify(payloads.web)]), null, "Creating web service");
  const webId = resourceId(webCreated, "service", payloads.web.name);
  console.log(`Created web service ${webId}.`);
  const webOrigin = publicWebOrigin(servicePorts(webId));
  payloads.api.runtimeEnvironment.Web__BaseUrl = webOrigin;
  payloads.api.runtimeEnvironment.Cors__AllowedOrigins__0 = webOrigin;
  const updated = runCli(withProject([
    "update", "service", "runtime-environment", "--service", apiId, "--input", JSON.stringify({ runtimeEnvironment: payloads.api.runtimeEnvironment })
  ]), null, "Setting public web URL and CORS origin");
  if (updated?.restartSuccessful === false) fail("Runtime environment was updated but Northflank did not confirm an API restart. Inspect the service before rerunning.");
  console.log(`Configured API Web__BaseUrl and CORS for ${webOrigin}.`);

  await verifyPublic(webOrigin, verifyTimeoutSeconds);
  console.log(`Deployment URL: ${webOrigin}`);
  console.log("Creation and HTTPS readiness succeeded. Functional verification is still required before calling the deployment complete.");
} catch (error) {
  fail(error instanceof Error ? error.message : "Deployment failed with an unknown error.");
}

function fail(message) {
  console.error(`TeamFlow deployment stopped: ${sanitize(message, secrets)}`);
  process.exit(1);
}
