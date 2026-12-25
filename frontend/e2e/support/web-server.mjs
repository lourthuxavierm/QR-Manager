// Starts the production build the way the Docker image does: the standalone server with its static files next to it.
import { cpSync, existsSync, readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import path from 'node:path';

const root = path.resolve(import.meta.dirname, '../..');
const app = path.join(root, '.next/standalone');
const fail = (text) => { console.error(text); process.exit(1); };
if (!existsSync(path.join(app, 'server.js'))) fail('There is no web build. Run "npm run e2e:build" first.');
// The address of the API is fixed when the app is built.
if (!readFileSync(path.join(root, '.next/routes-manifest.json'), 'utf8').includes('localhost:5380')) fail('This web build talks to another API. Run "npm run e2e:build" first.');
cpSync(path.join(root, '.next/static'), path.join(app, '.next/static'), { recursive: true });
cpSync(path.join(root, 'public'), path.join(app, 'public'), { recursive: true });
process.env.HOSTNAME = 'localhost';
process.chdir(app);
await import(pathToFileURL(path.join(app, 'server.js')).href);
