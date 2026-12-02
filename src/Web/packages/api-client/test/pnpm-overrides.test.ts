import { mkdirSync, mkdtempSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { intersects, satisfies } from 'semver';
import { describe, expect, it } from 'vitest';

const FIXED_MINIMATCH = '11.0.1';
const PATCHED_PACKAGE = '@redocly/openapi-core';

interface Installed {
  name: string;
  version: string;
  dependencies: Record<string, string>;
}

interface Override {
  line: number;
  text: string;
  name: string;
  selector: string;
}

function readInstalled(storeDirectory: string): Installed[] {
  const found = new Map<string, Installed>();
  for (const entry of readdirSync(storeDirectory, { withFileTypes: true }).filter((item) => item.isDirectory() && item.name !== 'node_modules')) {
    const modules = join(storeDirectory, entry.name, 'node_modules');
    for (const folder of readdirSync(modules, { withFileTypes: true })) {
      const parents = folder.name.startsWith('@') ? readdirSync(join(modules, folder.name)).map((name) => join(folder.name, name)) : [folder.name];
      for (const parent of parents) {
        const manifest = JSON.parse(readFileSync(join(modules, parent, 'package.json'), 'utf8')) as Partial<Installed>;
        const { name = '', version = '', dependencies = {} } = manifest;
        found.set(`${name}@${version}`, { name, version, dependencies });
      }
    }
  }
  return [...found.values()];
}

function override(line: number, text: string): Override {
  const key = (text.split(/:\s/, 1)[0] ?? '').replace(/^["']|["']$/g, '');
  const at = key.lastIndexOf('@');
  return at > 0 ? { line, text, name: key.slice(0, at), selector: key.slice(at + 1) } : { line, text, name: key, selector: '*' };
}

function readOverrides(workspace: string): Override[] {
  const lines = workspace.split('\n');
  const start = lines.findIndex((line) => line.startsWith('overrides:'));
  const block = lines.slice(start + 1);
  const end = block.findIndex((line) => !line.startsWith(' '));
  return block.slice(0, end === -1 ? block.length : end).map((text, index) => override(start + index + 2, text.trim()));
}

function lineOf(workspace: string, text: string): string {
  return String(workspace.split('\n').findIndex((line) => line.includes(text)) + 1);
}

function staleOverrides(installed: Installed[], workspace: string): string[] {
  const serves = ({ name, selector }: Override) => installed.some(({ dependencies }) => dependencies[name] !== undefined && intersects(dependencies[name], selector));
  return readOverrides(workspace)
    .filter((entry) => !serves(entry))
    .map(({ line, text }) => `No installed package asks for what line ${String(line)} of pnpm-workspace.yaml overrides: remove it, ${text}.`);
}

function patchedRange(workspace: string): string {
  return /'@redocly\/openapi-core@([^']+)'/.exec(workspace)?.[1] ?? '';
}

function asksForOldMinimatch({ dependencies }: Installed): boolean {
  const range = dependencies['minimatch'];
  return range !== undefined && !intersects(range, `>=${FIXED_MINIMATCH}`);
}

function stalePatch(installed: Installed[], workspace: string): string[] {
  const line = lineOf(workspace, `${PATCHED_PACKAGE}@`);
  const range = patchedRange(workspace);
  const candidates = installed.filter((entry) => entry.name === PATCHED_PACKAGE && satisfies(entry.version, range));
  if (candidates.length === 0) {
    return [`No installed ${PATCHED_PACKAGE} matches the patched range: remove line ${line} of pnpm-workspace.yaml, the patch.`];
  }
  return candidates.some(asksForOldMinimatch)
    ? []
    : [`${PATCHED_PACKAGE} no longer asks for a minimatch below ${FIXED_MINIMATCH}: remove line ${line} of pnpm-workspace.yaml, the patch.`];
}

function staleEntries(storeDirectory: string, workspace: string): string[] {
  const installed = readInstalled(storeDirectory);
  return [...staleOverrides(installed, workspace), ...stalePatch(installed, workspace)];
}

function fixtureStore(packages: Installed[]): string {
  const store = mkdtempSync(join(tmpdir(), 'pnpm-store-'));
  packages.forEach((manifest, index) => {
    const folder = join(store, 'entry-' + String(index), 'node_modules', ...manifest.name.split('/'));
    mkdirSync(folder, { recursive: true });
    writeFileSync(join(folder, 'package.json'), JSON.stringify(manifest));
  });
  return store;
}

function asking(name: string, version: string, minimatch?: string): Installed {
  return { name, version, dependencies: minimatch === undefined ? {} : { minimatch } };
}

const fixtureWorkspace = [
  'overrides:',
  '  minimatch@10: 11.0.8',
  '  minimatch@5: 11.0.8',
  '',
  'patchedDependencies:',
  "  '@redocly/openapi-core@^1.34.21': patches/@redocly__openapi-core.patch",
  '',
].join('\n');

describe('the pnpm overrides and the patch', () => {
  it('are still needed by the installed packages', () => {
    const workspace = readFileSync(new URL('../../../pnpm-workspace.yaml', import.meta.url), 'utf8');
    const store = fileURLToPath(new URL('../../../node_modules/.pnpm/', import.meta.url));

    expect(staleEntries(store, workspace)).toEqual([]);
  });

  it('are reported, by line, once every dependent asks for minimatch 11', () => {
    const fixture = fixtureStore([asking('eslint', '10.0.0', '^11.0.5'), asking(PATCHED_PACKAGE, '1.34.24', '^11.0.5')]);

    expect(staleEntries(fixture, fixtureWorkspace)).toEqual([
      expect.stringContaining('line 2 of pnpm-workspace.yaml overrides: remove it, minimatch@10: 11.0.8.'),
      expect.stringContaining('line 3 of pnpm-workspace.yaml overrides: remove it, minimatch@5: 11.0.8.'),
      expect.stringContaining('remove line 6 of pnpm-workspace.yaml, the patch.'),
    ]);
  });

  it('report the one override line no installed package still matches', () => {
    const fixture = fixtureStore([asking('eslint', '10.0.0', '^11.0.5'), asking(PATCHED_PACKAGE, '1.34.24', '^5.1.9')]);

    expect(staleEntries(fixture, fixtureWorkspace)).toEqual([expect.stringContaining('line 2 of')]);
  });

  it('report the patch once the patched package depends on minimatch no more', () => {
    const fixture = fixtureStore([asking('eslint', '9.0.0', '^10.0.3'), asking('glob', '7.2.3', '^5.1.9'), asking(PATCHED_PACKAGE, '1.34.24')]);

    expect(staleEntries(fixture, fixtureWorkspace)).toEqual([expect.stringContaining('no longer asks for a minimatch')]);
  });

  it('report the patch when no installed openapi-core matches the patched range', () => {
    const fixture = fixtureStore([asking('eslint', '9.0.0', '^10.0.3'), asking('old', '1.0.0', '^5.1.9'), asking(PATCHED_PACKAGE, '2.0.0', '^5.1.9')]);

    expect(staleEntries(fixture, fixtureWorkspace)).toEqual([expect.stringContaining('matches the patched range')]);
  });
});
