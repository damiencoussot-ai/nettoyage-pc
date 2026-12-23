// Essais de Velox Sync (réglages partagés) du service, en local avec Miniflare :  node licences/essais-presets.mjs
// (depuis le dossier où miniflare est installé, ou NODE_PATH). Les codes viennent de tests/Velox.Tests/VeloxSyncEssais.cs.
import { Miniflare } from 'miniflare';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const ici = path.dirname(fileURLToPath(import.meta.url));
let echecs = 0, n = 0;
const ok = (cond, nom) => { n++; if (!cond) { echecs++; console.log('ÉCHEC :', nom); } else console.log('ok :', nom); };
const mf = new Miniflare({ modules: true, scriptPath: path.join(ici, 'worker.js'), kvNamespaces: ['LICENCES'], compatibilityDate: '2025-06-01', bindings: { ADMIN_TOKEN: 'admin-essai', LIENS_PAIEMENT: 'plink_1' } });
const B = 'https://licences.exemple';
const CODE = 'VLX-0610-2001-5AV0';   // Ultra, arme réduite, Net, mes pas (calculé par Velox)
const envoyer = (p, objet, ip = '1.2.3.4', methode = 'POST') => mf.dispatchFetch(B + p, { method: methode, body: objet ? JSON.stringify(objet) : undefined, headers: { 'Content-Type': 'application/json', 'CF-Connecting-IP': ip } });
const classement = async (jeu) => (await (await mf.dispatchFetch(B + '/v1/presets?jeu=' + jeu)).json()).presets;

let r = await envoyer('/v1/presets', { code: 'VLX-0610-2001-5AV1', jeu: 'cod', nom: 'Faux' });
ok(r.status === 400, 'code à la somme de contrôle fausse refusé');
r = await envoyer('/v1/presets', { code: CODE, jeu: 'COD!', nom: 'Bon nom' });
ok(r.status === 400, 'jeu invalide refusé');
r = await envoyer('/v1/presets', { code: CODE, jeu: 'cod', nom: '<b>' });
ok(r.status === 400, 'nom trop court (une fois nettoyé) refusé');
r = await envoyer('/v1/presets', { code: CODE, jeu: 'cod', nom: '  Réglage <de> Damien  ' });
ok(r.status === 201, 'réglage publié');
r = await envoyer('/v1/presets', { code: CODE, jeu: 'cod', nom: 'Encore' });
ok(r.status === 409, 'même réglage publié deux fois : refusé');
let l = await classement('cod');
ok(l.length === 1 && l[0].code === CODE && l[0].nom === 'Réglage de Damien' && l[0].imports === 0, 'classement : nom nettoyé, 0 import');
ok((await classement('valorant')).length === 0, 'autre jeu : vide');

r = await envoyer('/v1/presets/import', { code: CODE, jeu: 'cod' });
ok((await r.json()).compte === true, 'import compté');
r = await envoyer('/v1/presets/import', { code: CODE, jeu: 'cod' });
ok((await r.json()).compte === false, 'second import de la même connexion : pas compté');
await envoyer('/v1/presets/import', { code: CODE, jeu: 'cod' }, '5.6.7.8');
l = await classement('cod');
ok(l[0].imports === 2, 'deux connexions : deux voix');
r = await envoyer('/v1/presets/import', { code: CODE, jeu: 'valorant' });
ok(r.status === 404, 'import d\'un réglage absent du classement : refusé');

// limite : 10 publications par jour et par connexion (codes différents)
const codes = ['VLX-04M0-0000-YRBG', 'VLX-04M0-0001-W03G', 'VLX-04M0-0080-WNE0', 'VLX-04M0-0081-DRYG', 'VLX-04M0-2000-3R0G', 'VLX-04M0-2001-ZHW0', 'VLX-04M0-2080-0E60', 'VLX-04M0-2081-MCF0', 'VLX-04M0-4000-EB9G', 'VLX-04M0-4001-DXSG', 'VLX-04M0-4080-YYT0'];   // force 40, toutes les combinaisons
let statuts = [];
for (const c of codes) statuts.push((await envoyer('/v1/presets', { code: c, jeu: 'apex', nom: 'Essai ' + c.slice(-4) }, '9.9.9.9')).status);
ok(statuts.filter((s) => s === 201).length === 10 && statuts.includes(429), '10 publications par jour et par connexion (' + statuts.join(',') + ')');

r = await mf.dispatchFetch(B + '/v1/presets?jeu=cod&code=' + CODE, { method: 'DELETE' });
ok(r.status === 403, 'retrait sans mot de passe refusé');
r = await mf.dispatchFetch(B + '/v1/presets?jeu=cod&code=' + CODE, { method: 'DELETE', headers: { Authorization: 'Bearer admin-essai' } });
ok(r.status === 200 && (await classement('cod')).length === 0, 'retrait par l\'éditeur');

await mf.dispose();
console.log(n - echecs + '/' + n + ' essais réussis');
process.exit(echecs ? 1 : 0);
