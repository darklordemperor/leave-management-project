#!/usr/bin/env node
/**
 * Writes a new PUSH_PRIVATE_KEY for push messages. Put it into .env, and keep it: with another key every browser has to
 * turn the notifications on again.
 * Usage: node scripts/push/generate-key.mjs
 */
import { createECDH } from 'node:crypto';

const key = createECDH('prime256v1');
key.generateKeys();
// Without zeros at the start it would be shorter
const bytes = Buffer.concat([Buffer.alloc(32), key.getPrivateKey()]).subarray(-32);
console.log(`PUSH_PRIVATE_KEY=${bytes.toString('base64url')}`);
