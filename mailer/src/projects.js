import { readdirSync, readFileSync } from "node:fs";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { timingSafeEqual, createHash } from "node:crypto";

export const PROJECTS_DIR = join(dirname(fileURLToPath(import.meta.url)), "..", "projects");

const REQUIRED_BRAND = ["name", "logoUrl", "accent", "accentText", "accentSoft", "background", "surface", "text", "muted", "line"];

// Reads every projects/<id>.json. The project's key is never in the file: it comes from the
// environment variable the file names in "keyEnv", so the config can live in git.
export function loadProjects(dir = PROJECTS_DIR) {
  const projects = new Map();
  for (const file of readdirSync(dir).filter(name => name.endsWith(".json"))) {
    const project = JSON.parse(readFileSync(join(dir, file), "utf8"));
    validateProject(project, file);
    projects.set(project.id, project);
  }
  return projects;
}

export function validateProject(project, source = project?.id) {
  const problems = [];
  if (!/^[a-z0-9-]+$/.test(project?.id ?? "")) problems.push('"id" must be lowercase letters, digits or dashes');
  for (const field of ["keyEnv", "from", "siteUrl"]) {
    if (!project?.[field]) problems.push(`"${field}" is missing`);
  }
  for (const field of REQUIRED_BRAND) {
    if (!project?.brand?.[field]) problems.push(`"brand.${field}" is missing`);
  }
  if (problems.length) throw new Error(`${source}: ${problems.join("; ")}`);
}

// Finds the project whose key (from its keyEnv variable) matches the bearer token.
export function findProjectByKey(projects, token, env = process.env) {
  if (!token) return null;
  const tokenHash = createHash("sha256").update(token).digest();
  for (const project of projects.values()) {
    const key = env[project.keyEnv];
    if (!key || key.length < 16) continue;
    const keyHash = createHash("sha256").update(key).digest();
    if (timingSafeEqual(tokenHash, keyHash)) return project;
  }
  return null;
}
