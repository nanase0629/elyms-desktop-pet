// Render locally. The short-lived binding URL stays off the command line.
const { readFileSync } = require('node:fs');
const QRCode = require('qrcode-terminal/vendor/QRCode');
const levels = require('qrcode-terminal/vendor/QRCode/QRErrorCorrectLevel');
const value = readFileSync(0, 'utf8').trim();
if (!value || value.length > 2048) process.exit(2);
const qr = new QRCode(-1, levels.M);
qr.addData(value);
qr.make();
process.stdout.write(qr.modules.map(row => row.map(on => on ? '1' : '0').join('')).join('\n'));
