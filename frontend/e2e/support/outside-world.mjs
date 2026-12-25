// The outside world for tests. A mail server that accepts every message over SMTP, keeps it in memory and shows it over HTTP;
// and a website for the destinations of QR codes, which only says which address was opened.
import http from 'node:http';
import net from 'node:net';

const messages = [];
const decode = (body, encoding) => {
  if (/base64/i.test(encoding)) return Buffer.from(body, 'base64').toString('utf8');
  if (!/quoted-printable/i.test(encoding)) return body;
  const bytes = body.replace(/=\r?\n/g, '').replace(/=([0-9A-F]{2})/gi, (_, hex) => String.fromCharCode(parseInt(hex, 16)));
  return Buffer.from(bytes, 'latin1').toString('utf8');
};
const read = (raw, to) => {
  const split = raw.indexOf('\r\n\r\n');
  const headers = raw.slice(0, split).replace(/\r\n[ \t]+/g, ' ');
  const header = (name) => headers.match(new RegExp(`^${name}: *(.*)$`, 'im'))?.[1].trim() ?? '';
  const subject = header('Subject').replace(/=\?utf-8\?B\?(.*?)\?=\s*/gi, (_, text) => Buffer.from(text, 'base64').toString('utf8'));
  return { to, subject, text: decode(raw.slice(split + 4), header('Content-Transfer-Encoding')) };
};

net.createServer((socket) => {
  let [buffer, inData, to] = ['', false, []];
  const say = (line) => socket.write(`${line}\r\n`);
  socket.setEncoding('latin1');
  socket.on('error', () => {});
  socket.on('data', (chunk) => {
    buffer += chunk;
    for (;;) {
      if (inData) {
        const end = buffer.indexOf('\r\n.\r\n');
        if (end < 0) return;
        messages.push(read(buffer.slice(0, end).replace(/^\.\./gm, '.'), to));
        [buffer, inData, to] = [buffer.slice(end + 5), false, []];
        say('250 Kept');
        continue;
      }
      const end = buffer.indexOf('\r\n');
      if (end < 0) return;
      const line = buffer.slice(0, end);
      buffer = buffer.slice(end + 2);
      if (/^RCPT TO:/i.test(line)) to.push(line.match(/<(.*?)>/)?.[1].toLowerCase());
      if (/^DATA/i.test(line)) { inData = true; say('354 Go on'); }
      else if (/^QUIT/i.test(line)) { say('221 Bye'); socket.end(); }
      else say('250 OK');
    }
  });
  say('220 test mail server');
}).listen(Number(process.env.MAIL_SMTP_PORT), '127.0.0.1');

http.createServer((request, response) => {
  if (!/^(127\.0\.0\.1|localhost)/.test(request.headers.host ?? '')) {
    response.setHeader('Content-Type', 'text/html');
    return response.end(`<p>Arrived at ${request.headers.host}${request.url}</p>`);
  }
  const { pathname, searchParams } = new URL(request.url, 'http://localhost');
  response.setHeader('Content-Type', 'application/json');
  response.end(JSON.stringify(pathname === '/messages' ? messages.filter((m) => m.to.includes(searchParams.get('to')?.toLowerCase())) : { ok: true }));
}).listen(Number(process.env.MAIL_HTTP_PORT), '127.0.0.1');
