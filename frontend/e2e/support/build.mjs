// The production build, pointed at the API of the browser tests (port 5380).
import { spawnSync } from 'node:child_process';

const result = spawnSync('npm', ['run', 'build'], { stdio: 'inherit', shell: process.platform === 'win32', env: { ...process.env, API_PROXY_TARGET: 'http://localhost:5380' } });
process.exit(result.status ?? 1);
