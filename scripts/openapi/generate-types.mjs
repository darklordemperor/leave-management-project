#!/usr/bin/env node
/**
 * Generates TypeScript API contract interfaces from an OpenAPI 3.x JSON document.
 * Usage:
 *   node scripts/openapi/generate-types.mjs [openapiUrlOrPath] [--check]
 * Default input: http://localhost:4200/openapi/v1.json
 * Output: frontend/src/app/core/api-types.generated.ts
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const args = process.argv.slice(2);
const checkOnly = args.includes('--check');
const source = args.find((a) => !a.startsWith('--')) ?? 'http://localhost:4200/openapi/v1.json';
const scriptDir = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(scriptDir, '../..');
const outFile = path.resolve(repoRoot, 'frontend/src/app/core/api-types.generated.ts');

async function loadSpec(input) {
  if (input.startsWith('http://') || input.startsWith('https://')) {
    const res = await fetch(input);
    if (!res.ok) {
      throw new Error(`Failed to fetch OpenAPI spec from ${input}: HTTP ${res.status}`);
    }
    return res.json();
  }
  return JSON.parse(fs.readFileSync(path.resolve(process.cwd(), input), 'utf8'));
}

function mapSchema(schema) {
  if (!schema) return 'unknown';
  if (schema.$ref) {
    return schema.$ref.split('/').pop();
  }
  if (Array.isArray(schema.anyOf)) {
    return schema.anyOf.map(mapSchema).join(' | ');
  }
  if (Array.isArray(schema.oneOf)) {
    return schema.oneOf.map(mapSchema).join(' | ');
  }
  if (Array.isArray(schema.type)) {
    const nonNull = schema.type.filter((t) => t !== 'null');
    const base = mapSchema({ ...schema, type: nonNull[0] ?? 'unknown' });
    return schema.type.includes('null') ? `${base} | null` : base;
  }
  if (schema.enum) {
    return schema.enum.map((v) => JSON.stringify(v)).join(' | ');
  }
  switch (schema.type) {
    case 'null':
      return 'null';
    case 'string':
      return 'string';
    case 'integer':
    case 'number':
      return 'number';
    case 'boolean':
      return 'boolean';
    case 'array':
      return `(${mapSchema(schema.items)})[]`;
    case 'object':
      if (!schema.properties) return 'Record<string, unknown>';
      return '{\n' + Object.entries(schema.properties)
        .map(([k, v]) => `  ${k}${(schema.required ?? []).includes(k) ? '' : '?'}: ${mapSchema(v)};`)
        .join('\n') + '\n}';
    default:
      return 'unknown';
  }
}

const spec = await loadSpec(source);
const schemas = spec.components?.schemas ?? {};
const lines = [
  '/* eslint-disable */',
  '// Auto-generated from OpenAPI v1. Do not edit manually.',
  ''
];

for (const name of Object.keys(schemas).sort()) {
  const schema = schemas[name];
  if (schema.type === 'object' && schema.properties) {
    lines.push(`export interface ${name} ${mapSchema(schema)}`);
  } else {
    lines.push(`export type ${name} = ${mapSchema(schema)};`);
  }
  lines.push('');
}

const generated = lines.join('\n');
if (checkOnly) {
  // Git may have written other line ends on Windows
  const current = fs.existsSync(outFile) ? fs.readFileSync(outFile, 'utf8').replaceAll('\r\n', '\n') : '';
  if (current !== generated) {
    console.error(`OpenAPI schema drift detected in ${outFile}. Run npm run generate:api-types.`);
    process.exit(1);
  }
  console.log('OpenAPI types are up to date.');
} else {
  fs.writeFileSync(outFile, generated, 'utf8');
  console.log(`Wrote ${Object.keys(schemas).length} OpenAPI schemas to ${outFile}`);
}
