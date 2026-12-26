// Essais de l'essai gratuit (une fois par PC), en local avec Miniflare 4 :  node licences/essais-essai.mjs  (voir essais.mjs)
import { Miniflare } from 'miniflare';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const ici = path.dirname(fileURLToPath(import.meta.url));
let echecs = 0, n = 0;
const ok = (cond, nom) => { n++; if (!cond) { echecs++; console.log('ÉCHEC :', nom); } else console.log('ok :', nom); };
const mf = new Miniflare({ modules: true, scriptPath: path.join(ici, 'worker.js'), kvNamespaces: ['LICENCES'], compatibilityDate: '2025-06-01', bindings: { ADMIN_TOKEN: 'motdepasse-admin-essai' } });
const kv = await mf.getKVNamespace('LICENCES');
const JOUR = 86400;
const pc = (x) => x.toString(16).padStart(32, '0');
const demander = async (ids, ecoule = 0, ip = '10.0.0.1') => {
  const r = await mf.dispatchFetch('https://licences.exemple/v1/essai', { method: 'POST', body: new URLSearchParams({ pc: ids.join(','), ecoule: String(ecoule) }).toString(), headers: { 'CF-Connecting-IP': ip, 'Content-Type': 'application/x-www-form-urlencoded' } });
  return [r.status, await r.json()];
};
const commencerIlYA = (id, jours) => kv.put('essai:' + pc(id), new Date(Date.now() - jours * JOUR * 1000).toISOString());
const proche = (a, b) => Math.abs(a - b) < 30;

let [s, j] = await demander([pc(1), pc(2)]);
ok(s === 200 && j.nouveau === true && j.ecoule === 0, 'PC inconnu : essai accordé en entier');
const cles = (await kv.list({ prefix: 'essai:' })).keys;
ok(cles.length === 2 && cles.every((k) => k.expiration > Date.now() / 1000 + 1000 * JOUR), 'les deux empreintes sont retenues, avec une date d’effacement');

await commencerIlYA(3, 3); await commencerIlYA(4, 3);
[s, j] = await demander([pc(3), pc(4)]);
ok(!j.nouveau && proche(j.ecoule, 3 * JOUR), 'traces effacées au 3e jour : l’essai reprend, il ne repart pas');

await commencerIlYA(5, 20);
[s, j] = await demander([pc(6), pc(5)]);
ok(!j.nouveau && proche(j.ecoule, 20 * JOUR), 'Windows réinstallé : reconnu par la carte mère');
[s, j] = await demander([pc(6)]);
ok(proche(j.ecoule, 20 * JOUR), 'la nouvelle empreinte de Windows est retenue avec la date d’origine');

[s, j] = await demander([pc(7)], 2 * JOUR);
ok(j.nouveau && proche(j.ecoule, 2 * JOUR), 'essai commencé avant cette version : son début est repris');
[s, j] = await demander([pc(7)], 5);
ok(proche(j.ecoule, 2 * JOUR), 'date du PC avancée : le service garde la plus ancienne');
[s, j] = await demander([pc(7)], 4 * JOUR);
ok(proche(j.ecoule, 4 * JOUR), 'début plus ancien : corrigé');

for (const [nom, ids, e] of [['vide', [''], 0], ['forme fausse', ['PC-1A2B3C4D'], 0], ['trois empreintes', [pc(1), pc(2), pc(3)], 0], ['temps négatif', [pc(1)], -5], ['temps illisible', [pc(1)], 'abc']]) {
  [s] = await demander(ids, e, '10.0.0.2');
  ok(s === 400, 'demande refusée : ' + nom);
}

for (let i = 0; i < 10; i++) [s] = await demander([pc(100 + i)], 0, '10.0.0.3');
ok(s === 200, '10 nouveaux essais par jour et par connexion');
[s, j] = await demander([pc(120)], 0, '10.0.0.3');
ok(s === 429 && j.error === 'too many trials', 'le 11e attend le lendemain');
[s, j] = await demander([pc(100)], 0, '10.0.0.3');
ok(s === 200 && !j.nouveau, 'un PC déjà connu n’est jamais bloqué par cette limite');
ok(!(await kv.list()).keys.some((k) => k.name.includes('10.0.0')), 'aucune adresse IP gardée');

await mf.dispose();
console.log(n - echecs + '/' + n + ' essais réussis');
process.exit(echecs ? 1 : 0);
