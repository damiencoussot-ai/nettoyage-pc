// Essais du relais IA du Témoin (/v1/ia), en local avec Miniflare :  node licences/essais-ia.mjs
import { Miniflare } from 'miniflare';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const ici = path.dirname(fileURLToPath(import.meta.url));
let n = 0, echecs = 0; const ok = (c, t) => { n++; if (!c) { echecs++; console.log('ÉCHEC :', t); } else console.log('ok :', t); };
let recu = null;
const mf = new Miniflare({
  modules: true, scriptPath: path.join(ici, 'worker.js'), kvNamespaces: ['LICENCES'], compatibilityDate: '2025-06-01',
  bindings: { MISTRAL_API_KEY: 'sk-secret', IA_QUOTA: '3', LIENS_PAIEMENT: 'plink_1' },
  outboundService: async (req) => { recu = { url: req.url, auth: req.headers.get('Authorization'), corps: await req.json() }; return new Response(JSON.stringify({ choices: [{ message: { content: 'Salut Damien.' } }] }), { headers: { 'Content-Type': 'application/json' } }); },
});
const kv = await mf.getKVNamespace('LICENCES');
const CLE = 'ABCDEF12-3456-7890-ABCD-EF1234567890';
await kv.put('lic:' + CLE, JSON.stringify({ cle: CLE, statut: 'active', activations: [{ id: 'pc-1', name: 'PC' }] }));
await kv.put('lic:' + 'ABCDEF12-3456-7890-ABCD-000000000000', JSON.stringify({ cle: 'ABCDEF12-3456-7890-ABCD-000000000000', statut: 'disabled', activations: [] }));
const ia = (o) => mf.dispatchFetch('https://x/v1/ia', { method: 'POST', body: JSON.stringify(o) });
const msgs = [{ role: 'system', content: 'tu es le Témoin' }, { role: 'user', content: 'Salut' }];
let r = await ia({ license_key: CLE.toLowerCase(), instance_id: 'pc-1', messages: msgs, max_tokens: 5000 });
let j = await r.json();
ok(r.status === 200 && j.texte === 'Salut Damien.', 'clé active : réponse transmise');
ok(recu && recu.auth === 'Bearer sk-secret' && recu.corps.max_tokens === 700 && recu.corps.model === 'mistral-small-latest', 'clé d\'API du serveur, plafond de longueur, modèle par défaut');
r = await ia({ license_key: 'ABCDEF12-3456-7890-ABCD-000000000000', messages: msgs }); ok(r.status === 403, 'clé désactivée refusée');
r = await ia({ license_key: 'inconnue', messages: msgs }); ok(r.status === 403, 'clé inconnue refusée');
r = await ia({ license_key: CLE, instance_id: 'autre-pc', messages: msgs }); ok(r.status === 403, 'PC non activé refusé');
r = await ia({ license_key: CLE, messages: msgs }); ok(r.status === 403, 'sans identifiant de PC : refusé');
r = await ia({ license_key: CLE, instance_id: 'pc-1', messages: [] }); ok(r.status === 400, 'demande vide refusée');
r = await ia({ license_key: CLE, instance_id: 'pc-1', messages: [{ role: 'user', content: 'x'.repeat(30000) }] }); ok(r.status === 400, 'demande trop longue refusée');
await ia({ license_key: CLE, instance_id: 'pc-1', messages: msgs }); await ia({ license_key: CLE, instance_id: 'pc-1', messages: msgs });
r = await ia({ license_key: CLE, instance_id: 'pc-1', messages: msgs }); ok(r.status === 429, 'quota du jour respecté (gardé dans KV)');
ok(await kv.get('ia:' + CLE + ':' + new Date().toISOString().slice(0, 10)) === '3', 'compteur du jour dans KV');
const mf2 = new Miniflare({ modules: true, scriptPath: path.join(ici, 'worker.js'), kvNamespaces: ['LICENCES'], compatibilityDate: '2025-06-01' });
r = await mf2.dispatchFetch('https://x/v1/ia', { method: 'POST', body: '{}' }); ok(r.status === 503, 'sans clé d\'API : pas encore activée');
console.log(`${n - echecs}/${n} essais réussis`);
await mf.dispose(); await mf2.dispose();
process.exit(echecs ? 1 : 0);
