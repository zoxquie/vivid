// Writes assets/crosshairs.gz, the crosshair catalog built into Fjord Vision.
//   node tools/crosshairs/make.js
// catalog.js is Fjord Sight's own design engine (fixed seed, so the ids and designs never change). Only this
// script uses it; the app reads the finished list. One line per crosshair: id, name, category number and the
// settings that differ from the default, as number=value in the order of SF in src/Sight.cs.
const fs = require('fs'), path = require('path'), zlib = require('zlib');
const X = require('./catalog.js');
const fields = [];
const walk = (schema, base, prefix) => { for (const k of Object.keys(schema)) Array.isArray(schema[k]) ? fields.push([prefix + k, schema[k]]) : walk(schema[k], base, prefix + k + '.'); };
walk(X.SCHEMA, X.BASE, '');
const num = (v, s) => s[0] === 'b' ? +v : s[0][0] === 'c' ? (v === null ? -1 : parseInt(v.slice(1), 16)) : s[0] === 'e' ? s[1].indexOf(v) : v;
const lines = [X.CATS.join('\t')];
for (const p of X.PRESETS) {
  const d = [];
  fields.forEach(([k, s], i) => { const v = X.getP(p.cfg, k); if (v !== X.getP(X.BASE, k)) d.push(i + '=' + num(v, s)); });
  lines.push([p.id, p.name, X.CATS.indexOf(p.cat), d.join(',')].join('\t'));
}
const out = path.join(__dirname, '..', '..', 'assets', 'crosshairs.gz');
fs.writeFileSync(out, zlib.gzipSync(lines.join('\n'), { level: 9 }));
console.log(X.PRESETS.length + ' crosshairs, ' + fs.statSync(out).size + ' bytes; fields: ' + fields.map(f => f[0]).join(' '));
