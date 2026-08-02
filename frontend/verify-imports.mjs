/**
 * Static import checker for the frontend.
 *
 * Resolves every relative and path-aliased import in src/ against the actual
 * files on disk and verifies the named bindings are really exported there.
 *
 * This is not a substitute for `ng build` — it does no type checking. It exists
 * to catch the class of mistake that a build would otherwise be the first to
 * find: a wrong path alias, a renamed export, a file that was never created.
 *
 * Run: node verify-imports.mjs
 */
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = dirname(fileURLToPath(import.meta.url));
const srcDir = join(root, 'src');

const aliases = {
  '@domain/': 'src/app/domain/',
  '@application/': 'src/app/application/',
  '@infrastructure/': 'src/app/infrastructure/',
  '@ui/': 'src/app/ui/',
  '@env/': 'src/environments/',
};

// Packages resolved by npm rather than by path; not our concern here.
const externalPrefixes = [
  '@angular/',
  'rxjs',
  'tslib',
  'zone.js',
  'chart.js',
  'node:',
];

function walk(dir) {
  const found = [];

  for (const entry of readdirSync(dir)) {
    const full = join(dir, entry);

    if (statSync(full).isDirectory()) {
      found.push(...walk(full));
    } else if (entry.endsWith('.ts')) {
      found.push(full);
    }
  }

  return found;
}

function resolveModule(specifier, fromFile) {
  for (const [prefix, target] of Object.entries(aliases)) {
    if (specifier.startsWith(prefix)) {
      return resolve(root, target + specifier.slice(prefix.length));
    }
  }

  if (specifier.startsWith('.')) {
    return resolve(dirname(fromFile), specifier);
  }

  return null;
}

function existingFile(base) {
  for (const candidate of [`${base}.ts`, join(base, 'index.ts'), base]) {
    try {
      if (statSync(candidate).isFile()) {
        return candidate;
      }
    } catch {
      // Keep trying the other candidates.
    }
  }

  return null;
}

/** Collects exported names via a deliberately simple scan of export declarations. */
function exportedNames(file) {
  const source = readFileSync(file, 'utf8');
  const names = new Set();

  const declaration =
    /export\s+(?:declare\s+)?(?:abstract\s+)?(?:const|let|var|function|class|interface|type|enum)\s+([A-Za-z_$][\w$]*)/g;

  for (const match of source.matchAll(declaration)) {
    names.add(match[1]);
  }

  // export { a, b as c }
  for (const match of source.matchAll(/export\s*\{([^}]*)\}/g)) {
    for (const part of match[1].split(',')) {
      const name = part.trim().split(/\s+as\s+/).pop()?.trim();
      if (name) {
        names.add(name);
      }
    }
  }

  return names;
}

const files = walk(srcDir);
const problems = [];
let checked = 0;

for (const file of files) {
  const source = readFileSync(file, 'utf8');
  const importRe = /import\s+(?:type\s+)?(?:\{([^}]*)\}|(\w+))?\s*(?:,\s*\{([^}]*)\})?\s*from\s*['"]([^'"]+)['"]/g;

  for (const match of source.matchAll(importRe)) {
    const specifier = match[4];

    if (externalPrefixes.some((prefix) => specifier.startsWith(prefix))) {
      continue;
    }

    const base = resolveModule(specifier, file);

    if (!base) {
      problems.push(`${rel(file)}: unresolved specifier '${specifier}'`);
      continue;
    }

    const target = existingFile(base);

    if (!target) {
      problems.push(`${rel(file)}: '${specifier}' does not resolve to a file`);
      continue;
    }

    checked += 1;

    const named = [match[1], match[3]]
      .filter(Boolean)
      .flatMap((group) => group.split(','))
      .map((name) => name.trim().split(/\s+as\s+/)[0].trim())
      .filter(Boolean);

    if (named.length === 0) {
      continue;
    }

    const available = exportedNames(target);

    for (const name of named) {
      if (!available.has(name)) {
        problems.push(`${rel(file)}: '${name}' is not exported by ${rel(target)}`);
      }
    }
  }
}

function rel(file) {
  return relative(root, file).replace(/\\/g, '/');
}

console.log(`Scanned ${files.length} TypeScript file(s); resolved ${checked} internal import(s).`);

if (problems.length === 0) {
  console.log('OK: every internal import resolves and every named binding is exported.');
  process.exit(0);
}

console.error(`\n${problems.length} problem(s):`);
for (const problem of problems) {
  console.error(`  - ${problem}`);
}
process.exit(1);
