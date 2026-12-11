// Fixture identities shared by the generator and the tests (no side effects).
import { createHash } from 'node:crypto';
export const didOf = name => createHash('sha256').update('fixture:' + name).digest('hex').slice(0, 32);
export const sidOf = name => createHash('sha256').update('sid:' + name).digest('hex').slice(0, 32);
