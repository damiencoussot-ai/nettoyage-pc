// Velox - service de licences (Cloudflare Worker, gratuit).
// Aussi : le bot Discord (abonnement, clés, /telecharger qui donne directement l'installateur, /avis, annonces).
//
// Rôle : quand Stripe confirme un paiement de « Velox Premium », créer une clé unique, la montrer
// au client juste après le paiement, la donner à l'application qui a lancé l'achat, et répondre aux
// vérifications de l'application (même format que l'API des licences de Lemon Squeezy : activate,
// validate, deactivate). Un remboursement ou une contestation désactive la clé.
//
// Branchements à créer dans Cloudflare (Workers > ce Worker > Settings) :
//   KV namespace  LICENCES                 (stockage des clés)
//   Secret        STRIPE_WEBHOOK_SECRET    (« whsec_… » du webhook Stripe en mode réel)
//   Secret        STRIPE_WEBHOOK_SECRET_TEST (facultatif : « whsec_… » du webhook en mode test)
//   Secret        ADMIN_TOKEN              (mot de passe de la page /admin, choisi par l'éditeur)
//   Variable      ACCEPTER_TEST = oui      (facultatif, pendant les essais : accepte les clés du mode test)
//   Variable      LIENS_PAIEMENT           (OBLIGATOIRE : identifiants plink_… des liens de paiement Velox, séparés par des virgules ; vide = aucun paiement accepté)
//
// Adresses :
//   POST /stripe                    webhook Stripe (événements checkout.session.*, customer.subscription.updated|deleted,
//                                   charge.refunded, charge.dispute.created)
//   GET  /merci?session_id=cs_…     page affichée après le paiement (lien « après paiement » du lien Stripe)
//   GET  /v1/achats/<référence>     l'application récupère la clé de l'achat qu'elle a lancé
//   POST /v1/licenses/activate|validate|deactivate   vérifications de l'application
//   GET/POST /admin                 page de l'éditeur : chercher une clé par e-mail, désactiver, libérer les PC
//   GET  /v1/presets?jeu=cod        Velox Sync : les 20 réglages de Pas boostés les plus importés pour ce jeu
//   POST /v1/presets                Velox Sync : publier un réglage {code "VLX-…", jeu, nom} (10 par jour et par connexion)
//   POST /v1/presets/import         Velox Sync : une voix pour ce réglage {code, jeu} (une par connexion et par mois)
//   DELETE /v1/presets?jeu=&code=   Velox Sync : retirer un réglage (en-tête Authorization: Bearer ADMIN_TOKEN)
//   POST /discord                   commandes Discord (/premium, /ma-cle, /telecharger, /essai, /score, /planete, /classement-planetes, /avis, /cle-offerte)
//                                   Le lundi, le déclencheur Cron publie le classement des planètes de la semaine dans #tes-captures
//   POST /v1/essai                  essai gratuit de 7 jours, une fois par PC {pc=empreintes, ecoule=secondes déjà passées} (essais-essai.mjs)
//   POST /v1/ia                     relais IA du Témoin (Velox Premium) : vérifie la clé, puis transmet à l'IA
//   GET  /v1/pilotes                dernier pilote graphique publié (NVIDIA lu chez NVIDIA, Intel/AMD si renseignés ; 6 h en cache)
//                                   Variables facultatives : PILOTE_INTEL et PILOTE_AMD au format « version|AAAA-MM-JJ|lien https »
//   GET  /v1/presence               identifiant public de l'application Discord (statut « Joue à Velox » de Velox 5.33)
//   POST /v1/erreurs                rapport d'erreurs anonyme envoyé par la personne (facultatif ; 5 par jour et par connexion, gardé 90 jours)
//                                   Variable facultative : ERREURS_MAX_JOUR (300 par défaut)
//
// Relais IA du Témoin (facultatif ; sans ce secret, /v1/ia répond « pas encore activée ») :
//   Secret        MISTRAL_API_KEY          (clé d'API de l'IA : elle ne quitte jamais ce serveur)
//   Variable      IA_URL                   (facultatif : https://api.mistral.ai/v1/chat/completions par défaut ; toute API compatible OpenAI)
//   Variable      IA_MODELE                (facultatif : mistral-small-latest par défaut)
//   Variable      IA_QUOTA                 (facultatif : demandes par jour et par clé, 150 par défaut)
//
// Discord (facultatif) : vendre Premium sur le serveur Discord et y donner les clés.
//   Variable      DISCORD_APP_ID           (« Application ID » de l'application Discord)
//   Variable      DISCORD_PUBLIC_KEY       (« Public Key » de l'application Discord)
//   Secret        DISCORD_BOT_TOKEN        (jeton du bot : messages privés et rôle Premium)
//   Variable      LIEN_PAIEMENT            (lien de paiement Stripe « https://buy.stripe.com/… », abonnement 9,99 €/mois)
//   Variable      LIEN_GESTION             (facultatif : portail client Stripe « https://billing.stripe.com/p/login/… » pour résilier)
//   Variable      DISCORD_GUILD_ID         (facultatif : identifiant du serveur, pour donner le rôle)
//   Variable      DISCORD_ROLE_PREMIUM     (facultatif : identifiant du rôle « Premium »)
//   Dans le portail Discord : « Interactions Endpoint URL » = https://<ce worker>/discord
//   Variable      DISCORD_SALON_AVIS       (facultatif : salon des avis /avis ; sinon le salon « avis » créé par « Organiser le serveur »)
//   Puis, une fois : page /admin, bouton « Installer les commandes Discord » (à refaire quand une commande change).
//
// Clés offertes (/cle-offerte) : à vie, ou pour 7, 30, 90 ou 365 jours. À la date de fin, la clé est désactivée
// (vérification de l'application et déclencheur Cron horaire), le rôle Premium est retiré si le membre n'a plus
// d'autre clé active, et le membre reçoit un message privé.

const LIMITE_PC = 3;
const PRODUIT = 'Velox Premium';
const PRIX = '9,99 € par mois', PRIX_COURT = '9,99 €/mois';
const CONTACT = 'nettoyagepcai@gmail.com';
const SITE = 'https://damiencoussot-ai.github.io/nettoyage-pc/';
const ENTETES_PAGE = {
  'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store', 'Referrer-Policy': 'no-referrer',
  'X-Robots-Tag': 'noindex', 'X-Content-Type-Options': 'nosniff', 'X-Frame-Options': 'DENY',
  'Content-Security-Policy': "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; img-src data:; form-action 'self'; base-uri 'none'",
};

export default {
  async fetch(requete, env, ctx) {
    const url = new URL(requete.url);
    const chemin = url.pathname.replace(/\/+$/, '') || '/';
    try {
      if (chemin === '/stripe' && requete.method === 'POST') return await webhook(requete, env);
      if (chemin === '/merci' && requete.method === 'GET') return await merci(url, env);
      if (chemin.startsWith('/v1/achats/') && requete.method === 'GET') return await achat(decodeURIComponent(chemin.slice(11)), env);
      if (chemin.startsWith('/v1/licenses/') && requete.method === 'POST') return await licences(chemin.slice(13), requete, env);
      if (chemin === '/v1/presets' || chemin === '/v1/presets/import') return await presets(chemin, url, requete, env);
      if (chemin === '/v1/essai' && requete.method === 'POST') return await essaiGratuit(requete, env);
      if (chemin === '/admin') return await admin(requete, env);
      if (chemin === '/discord' && requete.method === 'POST') return await discord(requete, env, ctx);
      if (chemin === '/v1/ia' && requete.method === 'POST') return await relaisIa(requete, env);
      if (chemin === '/v1/pilotes' && requete.method === 'GET') return await pilotes(env, ctx);
      // 5.33 : l'identifiant public de l'application Discord, pour le statut « Joue à Velox »
      if (chemin === '/v1/presence' && requete.method === 'GET') return new Response(JSON.stringify({ app: /^\d{17,20}$/.test(env.DISCORD_APP_ID || '') ? env.DISCORD_APP_ID : '' }), { headers: { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'public, max-age=86400' } });
      if (chemin === '/v1/erreurs' && requete.method === 'POST') return await erreurs(requete, env);
      if (chemin === '/') return new Response('Service de licences de Velox.\n', { headers: { 'Content-Type': 'text/plain; charset=utf-8' } });
      return json({ error: 'not found' }, 404);
    } catch (e) {
      console.log('erreur', e && e.stack || e);
      return json({ error: 'internal error' }, 500);
    }
  },
  // déclencheur Cron de Cloudflare (toutes les heures) : annonce une nouvelle version de Velox sur Discord et termine les clés offertes arrivées à leur fin
  async scheduled(evenement, env, ctx) {
    ctx.waitUntil(annoncerVersion(env, false).then((t) => console.log('annonce', t)).catch((e) => console.log('annonce', e)));
    ctx.waitUntil(publierClassement(env).then((t) => console.log('classement', t)).catch((e) => console.log('classement', e)));
    ctx.waitUntil(expirerClesOffertes(env).then((n) => console.log('clés offertes expirées', n)).catch((e) => console.log('expiration', e)));
  },
};

// ------------------------------------------------------------ Velox Sync (réglages partagés, classement par jeu)
// Rien de personnel n'est gardé : le code (force, arme, style, mes pas), le jeu, le nom choisi et le nombre d'imports.
// Les limites par connexion utilisent une empreinte de l'adresse IP (jamais l'adresse elle-même), effacée seule.
const ALPHABET_VLX = '0123456789ABCDEFGHJKMNPQRSTVWXYZ';
const FORME_VLX = /^VLX(-[0-9A-HJKMNP-TV-Z]{4}){3}$/;
const CLE_JEU = /^[a-z0-9]{1,24}$/;

async function codeValable(code) {
  if (!FORME_VLX.test(code)) return false;
  let v = 0n;
  for (const c of code.slice(4).replace(/-/g, '')) v = (v << 5n) | BigInt(ALPHABET_VLX.indexOf(c));
  if ((v & 0xFn) !== 0n) return false;
  v >>= 4n;
  const o = new Uint8Array(7);
  for (let i = 6; i >= 0; i--) { o[i] = Number(v & 0xFFn); v >>= 8n; }
  if (o[0] !== 1 || o[1] > 130 || o[2] > 2 || o[3] > 1 || o[4] > 1) return false;
  const b64 = btoa(String.fromCharCode(...o.slice(0, 5)));
  const h = new Uint8Array(await crypto.subtle.digest('SHA-256', enc('velox-sync:' + b64)));
  return o[5] === h[0] && o[6] === h[1];
}

function nomPreset(nom) {
  const s = String(nom || '').trim().replace(/[^\p{L}\p{N} \-_'.!#&()]/gu, '').replace(/\s+/g, ' ').trim().slice(0, 32).trim();
  return s.length >= 3 ? s : '';
}

async function empreinteIp(requete) {
  const ip = requete.headers.get('CF-Connecting-IP') || 'inconnue';
  return hex(await crypto.subtle.digest('SHA-256', enc('velox-sync-ip:' + ip))).slice(0, 24);
}

async function presets(chemin, url, requete, env) {
  if (chemin === '/v1/presets' && requete.method === 'GET') {
    const jeu = url.searchParams.get('jeu') || '';
    if (!CLE_JEU.test(jeu)) return json({ error: 'jeu' }, 400);
    const l = await env.LICENCES.list({ prefix: 'preset:' + jeu + ':', limit: 1000 });
    const tries = l.keys.filter((k) => k.metadata && k.metadata.nom)
      .map((k) => ({ code: k.name.slice(('preset:' + jeu + ':').length), nom: k.metadata.nom, imports: k.metadata.n || 0 }))
      .sort((a, b) => b.imports - a.imports).slice(0, 20);
    return new Response(JSON.stringify({ jeu, presets: tries }), { headers: { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'public, max-age=60' } });
  }
  if (chemin === '/v1/presets' && requete.method === 'DELETE') {
    const auth = requete.headers.get('Authorization') || '';
    if (!env.ADMIN_TOKEN || !egal(auth, 'Bearer ' + env.ADMIN_TOKEN)) return json({ error: 'forbidden' }, 403);
    const jeu = url.searchParams.get('jeu') || '', code = url.searchParams.get('code') || '';
    if (!CLE_JEU.test(jeu) || !FORME_VLX.test(code)) return json({ error: 'bad request' }, 400);
    await env.LICENCES.delete('preset:' + jeu + ':' + code);
    return json({ ok: true });
  }
  if (requete.method !== 'POST') return json({ error: 'not found' }, 404);
  let d;
  try { d = JSON.parse(await requete.text()); } catch (e) { return json({ error: 'json' }, 400); }
  const code = String(d && d.code || ''), jeu = String(d && d.jeu || '');
  if (!CLE_JEU.test(jeu) || !(await codeValable(code))) return json({ error: 'bad request' }, 400);
  const cle = 'preset:' + jeu + ':' + code;
  const ip = await empreinteIp(requete);
  if (chemin === '/v1/presets') {
    const nom = nomPreset(d.nom);
    if (!nom) return json({ error: 'nom' }, 400);
    if (await env.LICENCES.get(cle)) return json({ error: 'exists' }, 409);
    const jour = new Date().toISOString().slice(0, 10), cleLimite = 'rlp:' + ip + ':' + jour;
    const deja = parseInt(await env.LICENCES.get(cleLimite) || '0', 10);
    if (deja >= 10) return json({ error: 'too many' }, 429);
    await env.LICENCES.put(cleLimite, String(deja + 1), { expirationTtl: 2 * 86400 });
    await env.LICENCES.put(cle, JSON.stringify({ code, jeu, nom, cree: new Date().toISOString() }), { metadata: { nom, n: 0 } });
    return json({ ok: true }, 201);
  }
  // import : une voix par connexion, par réglage et par mois
  const existant = await env.LICENCES.getWithMetadata(cle);
  if (!existant || !existant.value) return json({ ok: false }, 404);
  const cleVoix = 'imp:' + ip + ':' + jeu + ':' + code;
  if (await env.LICENCES.get(cleVoix)) return json({ ok: true, compte: false });
  await env.LICENCES.put(cleVoix, '1', { expirationTtl: 30 * 86400 });
  const meta = existant.metadata || {};
  await env.LICENCES.put(cle, existant.value, { metadata: { nom: meta.nom || '', n: (meta.n || 0) + 1 } });
  return json({ ok: true, compte: true });
}

// ------------------------------------------------------------ outils
const enc = (t) => new TextEncoder().encode(t);
const hex = (buf) => [...new Uint8Array(buf)].map((b) => b.toString(16).padStart(2, '0')).join('');
function egal(a, b) {
  a = String(a); b = String(b);
  if (a.length !== b.length) return false;
  let d = 0;
  for (let i = 0; i < a.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return d === 0;
}
// ------------------------------------------------------------ 5.32 : dernier pilote graphique
// NVIDIA : service public de recherche de pilotes (pilote « Game Ready » WHQL, Windows 10/11 64 bits, DCH) ; un seul
// pilote couvre toutes les GeForce récentes. Intel et AMD n'ont pas de service public simple : l'éditeur peut les
// renseigner (variables PILOTE_INTEL, PILOTE_AMD), sinon Velox ne compare pas. Réponse gardée 6 heures.
const NVIDIA_PILOTES = 'https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup&psid=127&pfid=995&osID=57&languageCode=1033&isWHQL=1&dch=1&sort1=0&numberOfResults=1';

function piloteManuel(valeur) {
  const [version, date, lien] = String(valeur || '').split('|').map(x => x.trim());
  if (!/^\d{1,4}(\.\d{1,5}){1,3}$/.test(version || '')) return null;
  return { version, date: /^\d{4}-\d{2}-\d{2}$/.test(date || '') ? date : '', lien: /^https:\/\//.test(lien || '') ? lien : '' };
}

async function pilotes(env, ctx) {
  // le cache de Cloudflare ne marche pas sur une adresse *.workers.dev : la réponse est gardée 6 heures dans KV
  const garde = await env.LICENCES.get('pilotes:cache');
  const entetes = { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'public, max-age=21600' };
  if (garde) return new Response(garde, { headers: entetes });
  const r = {};
  try {
    const rep = await fetch(NVIDIA_PILOTES, { headers: { 'User-Agent': 'Velox' } });
    const d = await rep.json();
    const info = d && d.IDS && d.IDS[0] && d.IDS[0].downloadInfo;
    if (info && /^\d{3}\.\d{2}$/.test(info.Version || '')) {
      const t = Date.parse(decodeURIComponent(info.ReleaseDateTime || ''));
      r.nvidia = {
        version: info.Version,
        date: isNaN(t) ? '' : new Date(t).toISOString().slice(0, 10),
        lien: 'https://www.nvidia.com/fr-fr/drivers/',
      };
    }
  } catch (e) { console.log('pilotes nvidia', e && e.message); }
  const intel = piloteManuel(env.PILOTE_INTEL); if (intel) r.intel = intel;
  const amd = piloteManuel(env.PILOTE_AMD); if (amd) r.amd = amd;
  const texte = JSON.stringify(r);
  // NVIDIA injoignable : on ne garde que 30 minutes, pour réessayer bientôt
  ctx.waitUntil(env.LICENCES.put('pilotes:cache', texte, { expirationTtl: r.nvidia ? 21600 : 1800 }));
  return new Response(texte, { headers: entetes });
}

// ------------------------------------------------------------ 5.32 : rapports d'erreurs anonymes (facultatifs)
// Envoyés seulement si la personne a coché l'option ET cliqué « Envoyer » après avoir vu le texte. Ni clé, ni
// identifiant de PC, ni adresse IP ne sont gardés : l'IP sert seulement, sous forme d'empreinte, à limiter
// les envois (5 par jour et par connexion), le temps d'une journée. Les rapports sont effacés au bout de 90 jours.
async function empreinte(texte) {
  const h = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(texte));
  return [...new Uint8Array(h)].slice(0, 12).map((x) => x.toString(16).padStart(2, '0')).join('');
}

async function erreurs(requete, env) {
  const brut = await requete.text();
  if (brut.length > 16000) return json({ error: 'trop long' }, 413);
  let d; try { d = JSON.parse(brut); } catch { return json({ error: 'json invalide' }, 400); }
  const texte = String(d && d.texte || '').slice(0, 12000);
  const version = String(d && d.version || '').slice(0, 12);
  if (!texte.trim() || !/^\d{1,2}\.\d{1,3}$/.test(version)) return json({ error: 'rapport vide' }, 400);
  const jour = new Date().toISOString().slice(0, 10);
  const ip = await empreinte((requete.headers.get('CF-Connecting-IP') || '?') + jour + (env.ADMIN_TOKEN || ''));
  const marque = 'errip:' + ip + ':' + jour, total = 'errjour:' + jour;
  const n = Number(await env.LICENCES.get(marque)) || 0, t = Number(await env.LICENCES.get(total)) || 0;
  if (n >= 5 || t >= Number(env.ERREURS_MAX_JOUR || 300)) return json({ error: 'trop d\'envois aujourd\'hui' }, 429);
  await env.LICENCES.put(marque, String(n + 1), { expirationTtl: 90000 });
  await env.LICENCES.put(total, String(t + 1), { expirationTtl: 90000 });
  const date = new Date().toISOString();
  await env.LICENCES.put('err:' + date + ':' + crypto.randomUUID().slice(0, 8), JSON.stringify({ date, version, texte }), { expirationTtl: 90 * 86400 });
  return json({ ok: true });
}

function json(objet, statut = 200) {
  return new Response(JSON.stringify(objet), { status: statut, headers: { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' } });
}
const echapper = (t) => String(t == null ? '' : t).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
async function lire(env, cle) { const v = await env.LICENCES.get(cle); return v ? JSON.parse(v) : null; }
async function ecrire(env, lic) { await env.LICENCES.put('lic:' + lic.cle, JSON.stringify(lic)); }
const formatCle = (c) => /^[A-F0-9]{8}-[A-F0-9]{4}-[A-F0-9]{4}-[A-F0-9]{4}-[A-F0-9]{12}$/.test(c || '');
const formatRef = (r) => /^[A-Za-z0-9_-]{24,200}$/.test(r || '');

// ------------------------------------------------------------ clés offertes à durée limitée
const JOUR = 86400000, DUREES = [0, 7, 30, 90, 365], RAISON_FIN = 'clé offerte expirée';
const expiree = (lic) => !!(lic && lic.fin) && Date.parse(lic.fin) <= Date.now();
/** « 2026-12-15T… » → « 15/12/2026 » (date UTC, comme la date de fin enregistrée). */
const dateFr = (iso) => { const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso || ''); return m ? m[3] + '/' + m[2] + '/' + m[1] : ''; };
const nomDuree = (j) => (j === 0 ? 'à vie' : j === 365 ? '1 an' : j + ' jours');

/** Le membre n'a plus aucune clé active : le rôle Premium lui est retiré (une clé désactivée ne retire pas le rôle donné par une autre). */
async function retirerRoleSiPlusRien(env, id) {
  const liste = JSON.parse(await env.LICENCES.get('discord:' + id) || '[]');
  for (const c of liste) { const l = await lire(env, 'lic:' + c); if (l && l.statut === 'active' && !expiree(l)) return; }
  await roleDiscord(env, id, false);
}

/** Clé offerte arrivée à sa date de fin : désactivée (une seule fois), rôle retiré, message privé au membre. Vrai si elle vient d'expirer. */
async function expirerSiBesoin(env, lic) {
  if (!expiree(lic) || lic.statut !== 'active') return false;
  lic.statut = 'disabled'; lic.raison = RAISON_FIN; lic.modifiee = new Date().toISOString();
  await ecrire(env, lic);
  await env.LICENCES.delete('fin:' + lic.fin + ':' + lic.cle);
  if (lic.discord) {
    await retirerRoleSiPlusRien(env, lic.discord);
    const canal = await appelDiscord(env, 'POST', '/users/@me/channels', { recipient_id: lic.discord });
    if (canal && canal.id) await appelDiscord(env, 'POST', '/channels/' + canal.id + '/messages', { allowed_mentions: { parse: [] }, embeds: [{
      title: 'Ta clé Velox Premium offerte est terminée', color: OR,
      description: 'Merci d\'avoir testé **' + PRODUIT + '** ! Les outils Premium se verrouillent sur tes PC (rien n\'est supprimé).\n\n' +
        '• Ton avis compte : `/avis` sur le serveur, positif ou négatif, il est publié tel quel.\n• Pour garder Premium : `/premium` (' + PRIX_COURT + ', sans engagement).' }] });
  }
  return true;
}

/** Déclencheur Cron : désactive les clés offertes arrivées à leur fin (10 par passage, les plus anciennes d'abord). */
async function expirerClesOffertes(env) {
  const liste = await env.LICENCES.list({ prefix: 'fin:', limit: 10 });
  let n = 0;
  for (const k of liste.keys) {
    const reste = k.name.slice(4), i = reste.lastIndexOf(':'), fin = reste.slice(0, i), cle = reste.slice(i + 1);
    if (Date.parse(fin) > Date.now()) break;                    // clés triées par date de fin : les suivantes ne sont pas finies
    const lic = await lire(env, 'lic:' + cle);
    if (lic && lic.fin === fin && await expirerSiBesoin(env, lic)) n++;
    await env.LICENCES.delete(k.name);
  }
  return n;
}

// ------------------------------------------------------------ webhook Stripe
async function signatureValide(corps, entete, secret) {
  if (!secret || !entete) return false;
  let t = ''; const v1 = [];
  for (const morceau of entete.split(',')) {
    const i = morceau.indexOf('=');
    if (i < 0) continue;
    const k = morceau.slice(0, i).trim(), v = morceau.slice(i + 1).trim();
    if (k === 't') t = v; else if (k === 'v1') v1.push(v);
  }
  if (!/^\d+$/.test(t) || v1.length === 0) return false;
  if (Math.abs(Date.now() / 1000 - Number(t)) > 300) return false;   // signature de plus de 5 minutes : rejouée ?
  const k = await crypto.subtle.importKey('raw', enc(secret), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
  const attendu = hex(await crypto.subtle.sign('HMAC', k, enc(t + '.' + corps)));
  return v1.some((s) => egal(s, attendu));
}

async function webhook(requete, env) {
  const corps = await requete.text();
  const entete = requete.headers.get('Stripe-Signature') || '';
  const reel = await signatureValide(corps, entete, env.STRIPE_WEBHOOK_SECRET);
  const test = !reel && await signatureValide(corps, entete, env.STRIPE_WEBHOOK_SECRET_TEST);
  if (!reel && !test) return json({ error: 'signature invalide' }, 400);
  const ev = JSON.parse(corps);
  const o = ev.data && ev.data.object || {};
  if (reel && ev.livemode === false) return json({ ignore: 'événement de test sur le webhook réel' });
  switch (ev.type) {
    case 'checkout.session.completed':
    case 'checkout.session.async_payment_succeeded':
      if (o.payment_status === 'paid' && lienAccepte(o, env)) await creerLicence(env, o);
      break;
    case 'customer.subscription.updated':
    case 'customer.subscription.deleted':
      await suivreAbonnement(env, o, ev.type);
      break;
    case 'charge.refunded':
      if (o.refunded === true || (o.amount_refunded >= o.amount && o.amount > 0)) await desactiverParPaiement(env, o.payment_intent, 'remboursée');
      break;
    case 'charge.dispute.created':
      await desactiverParPaiement(env, o.payment_intent, 'contestée');
      break;
  }
  return json({ recu: true });
}

function lienAccepte(session, env) {
  const liste = String(env.LIENS_PAIEMENT || '').split(',').map((s) => s.trim()).filter(Boolean);
  // aucun lien configuré : aucun paiement n'est accepté (sinon un paiement pour un autre produit du même compte Stripe
  // créerait une licence Velox)
  if (liste.length === 0) { console.log('Paiement ignoré : la variable LIENS_PAIEMENT est vide.'); return false; }
  return liste.includes(session.payment_link || '');
}

async function creerLicence(env, s) {
  const deja = await env.LICENCES.get('ses:' + s.id);
  if (deja) return deja;
  const cle = crypto.randomUUID().toUpperCase();
  const client = s.customer_details || {};
  const lic = {
    cle, statut: 'active', raison: '', email: String(client.email || '').toLowerCase(), nom: client.name || '',
    session: s.id, paiement: s.payment_intent || '', ref: formatRef(s.client_reference_id) ? s.client_reference_id : '',
    montant: s.amount_total, devise: s.currency || '', test: s.livemode === false, creee: new Date().toISOString(), activations: [],
    abonnement: s.mode === 'subscription' && s.subscription ? String(s.subscription) : '',
  };
  await ecrire(env, lic);
  await env.LICENCES.put('ses:' + s.id, cle);
  if (lic.abonnement) await env.LICENCES.put('sub:' + lic.abonnement, cle);
  if (lic.paiement) await env.LICENCES.put('pi:' + lic.paiement, cle);
  if (lic.ref) await env.LICENCES.put('ref:' + lic.ref, cle, { expirationTtl: 90 * 86400 });
  if (lic.email) await env.LICENCES.put('mail:' + lic.email + ':' + cle, '1');
  // achat lancé depuis Discord (/premium) : la clé arrive aussi en message privé, avec le rôle Premium
  const idDiscord = /^discord_(\d{15,22})_/.exec(lic.ref || '');
  if (idDiscord && (!lic.test || env.ACCEPTER_TEST === 'oui')) await donnerSurDiscord(env, idDiscord[1], lic, 'achat');
  return cle;
}

/** Abonnement : la clé reste active tant qu'il est payé ; résilié ou impayé, elle se désactive (et le rôle Discord est retiré).
 *  « past_due » (paiement en retard, Stripe réessaie) garde la clé active quelques jours. */
async function suivreAbonnement(env, sub, type) {
  const cle = sub && sub.id ? await env.LICENCES.get('sub:' + sub.id) : null;
  if (!cle) return;
  const lic = await lire(env, 'lic:' + cle);
  if (!lic) return;
  const fini = type === 'customer.subscription.deleted' || ['canceled', 'unpaid', 'incomplete_expired'].includes(sub.status);
  const actif = !fini && ['active', 'trialing', 'past_due'].includes(sub.status);
  if (fini && lic.statut === 'active') {
    lic.statut = 'disabled'; lic.raison = 'abonnement terminé'; lic.modifiee = new Date().toISOString();
    await ecrire(env, lic);
    if (lic.discord) await retirerRoleSiPlusRien(env, lic.discord);
  } else if (actif && lic.statut === 'disabled' && lic.raison === 'abonnement terminé') {
    lic.statut = 'active'; lic.raison = ''; lic.modifiee = new Date().toISOString();
    await ecrire(env, lic);
    if (lic.discord) await roleDiscord(env, lic.discord, true);
  }
}

async function desactiverParPaiement(env, paiement, raison) {
  if (!paiement) return;
  const cle = await env.LICENCES.get('pi:' + paiement);
  if (!cle) return;
  const lic = await lire(env, 'lic:' + cle);
  if (!lic) return;
  lic.statut = 'disabled'; lic.raison = raison; lic.modifiee = new Date().toISOString();
  await ecrire(env, lic);
  if (lic.discord) await retirerRoleSiPlusRien(env, lic.discord);   // remboursement : le rôle Premium est retiré (sauf autre clé active)
}

// ------------------------------------------------------------ après le paiement
async function merci(url, env) {
  const session = url.searchParams.get('session_id') || '';
  const essai = Math.min(60, Math.max(0, parseInt(url.searchParams.get('essai') || '0', 10) || 0));
  if (!/^cs_(test|live)_[A-Za-z0-9]{10,200}$/.test(session)) return page('Lien incomplet', '<p>Ce lien ne contient pas de numéro de commande. Si vous venez de payer, ouvrez Velox : onglet Premium, ou écrivez à ' + CONTACT + '.</p>', 400);
  const cle = await env.LICENCES.get('ses:' + session);
  const lic = cle ? await lire(env, 'lic:' + cle) : null;
  if (!lic) {
    if (essai >= 45) return page('Paiement reçu', '<p>Votre paiement est enregistré, mais la clé n\'est pas encore prête. Rechargez cette page dans quelques minutes.</p><p>Si vous avez acheté depuis Velox, Premium s\'activera tout seul dans l\'application. Sinon, écrivez à <b>' + CONTACT + '</b> avec l\'adresse e-mail utilisée pour l\'achat : nous vous enverrons votre clé.</p>');
    const suite = '/merci?session_id=' + encodeURIComponent(session) + '&essai=' + (essai + 1);
    return page('Préparation de votre clé…', '<p class="attente">Paiement reçu. Votre clé est en cours de création, cela prend quelques secondes.</p><p class="petit">La page se met à jour toute seule.</p>', 200, '<meta http-equiv="refresh" content="3;url=' + echapper(suite) + '">');
  }
  if (lic.statut !== 'active') return page('Clé désactivée', '<p>Cette commande a été remboursée ou contestée : la clé n\'est plus active. Pour toute question : ' + CONTACT + '.</p>');
  const corps = '<p>Merci pour votre achat ! Voici votre clé ' + PRODUIT + ' :</p>' +
    '<div class="cle" id="cle">' + echapper(lic.cle) + '</div>' +
    '<p><button type="button" id="copier">Copier la clé</button> <span id="copiee" class="petit"></span></p>' +
    '<ul><li><b>Si vous avez acheté depuis Velox</b>, Premium s\'active tout seul : revenez simplement dans l\'application.</li>' +
    '<li><b>Sinon</b>, ouvrez Velox, onglet <b>Premium</b>, bouton <b>« J\'ai une clé »</b>, et collez la clé.</li>' +
    '<li>La clé fonctionne sur ' + LIMITE_PC + ' PC à la fois. <b>Gardez-la</b> (notez-la ou faites une capture d\'écran) pour vos autres PC.</li></ul>' +
    '<p class="petit">Le reçu et la facture vous sont envoyés par e-mail par Link, le service de paiement de Stripe. Satisfait ou remboursé 14 jours : écrivez à ' + CONTACT + '. ' +
    (lic.test ? '<b>Clé de test : elle ne fonctionne qu\'avec la boutique en mode test.</b>' : '') + '</p>' +
    '<script>document.getElementById("copier").onclick=function(){var t=document.getElementById("cle").textContent,m=document.getElementById("copiee");' +
    'function ok(){m.textContent="Copiée."}function non(){var r=document.createRange();r.selectNodeContents(document.getElementById("cle"));var s=getSelection();s.removeAllRanges();s.addRange(r);m.textContent="Sélectionnée : faites Ctrl+C."}' +
    'if(navigator.clipboard){navigator.clipboard.writeText(t).then(ok,non)}else non()};</script>';
  return page('Votre clé Premium', corps);
}

function page(titre, corps, statut = 200, entete = '') {
  const html = '<!doctype html><html lang="fr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">' + entete +
    '<title>' + echapper(titre) + ' · Velox</title><style>' +
    ':root{--fond:#060A12;--carte:#0A1220;--bord:#18323F;--texte:#DDEBF5;--discret:#8AA0B4;--accent:#3DF5FF;color-scheme:dark}' +
    '@media (prefers-color-scheme:light){:root{--fond:#EEF3F7;--carte:#fff;--bord:#CBD9E3;--texte:#0E1C26;--discret:#4C6170;--accent:#007A9E;color-scheme:light}}' +
    'body{margin:0;background:var(--fond);color:var(--texte);font:16px/1.6 "Segoe UI",system-ui,sans-serif}' +
    'main{max-width:640px;margin:0 auto;padding:40px max(16px,env(safe-area-inset-left,0px)) 56px}' +
    '.marque{font:600 1.1rem "Bahnschrift","Segoe UI",sans-serif;color:var(--texte);text-decoration:none}' +
    'h1{font:600 1.8rem/1.2 "Bahnschrift","Segoe UI",sans-serif;margin:24px 0 16px}' +
    '.cle{font:600 1.25rem "Cascadia Mono",Consolas,monospace;letter-spacing:.04em;background:var(--carte);border:1px solid var(--accent);padding:16px;margin:12px 0;overflow-wrap:anywhere;user-select:all}' +
    'button{font:600 1rem "Segoe UI",sans-serif;padding:10px 18px;border:0;border-radius:3px;background:var(--accent);color:#04121A;cursor:pointer}' +
    '.petit{color:var(--discret);font-size:.9rem}ul{padding-left:20px}li{margin:6px 0}.attente::before{content:"◌ ";color:var(--accent)}a{color:var(--accent)}' +
    '</style></head><body><main><a class="marque" href="' + SITE + '">Velox</a><h1>' + echapper(titre) + '</h1>' + corps + '</main></body></html>';
  return new Response(html, { status: statut, headers: ENTETES_PAGE });
}

// ------------------------------------------------------------ l'application récupère sa clé
async function achat(ref, env) {
  if (!formatRef(ref)) return json({ status: 'invalid' }, 400);
  const cle = await env.LICENCES.get('ref:' + ref);
  if (!cle) return json({ status: 'pending' });
  const lic = await lire(env, 'lic:' + cle);
  if (!lic || lic.statut !== 'active') return json({ status: 'disabled' });
  return json({ status: 'paid', license_key: lic.cle, test: lic.test });
}

// ------------------------------------------------------------ vérifications (format de l'API Lemon Squeezy)
function meta(lic, env) {
  return { store_id: Number(env.STORE_ID || 1), product_id: Number(env.PRODUCT_ID || 1), product_name: PRODUIT, order_id: lic.session, customer_name: lic.nom, customer_email: lic.email };
}
function infoCle(lic) {
  return { status: lic.statut === 'active' ? 'active' : lic.raison === RAISON_FIN ? 'expired' : 'disabled', key: lic.cle, activation_limit: LIMITE_PC, activation_usage: lic.activations.length, created_at: lic.creee, expires_at: lic.fin || null };
}

async function licences(action, requete, env) {
  let champs;
  try { champs = new URLSearchParams(await requete.text()); } catch { return json({ error: 'requête illisible' }, 400); }
  const cle = String(champs.get('license_key') || '').trim().toUpperCase();
  const absente = { activate: 'activated', validate: 'valid', deactivate: 'deactivated' }[action];
  if (!absente) return json({ error: 'not found' }, 404);
  const lic = formatCle(cle) ? await lire(env, 'lic:' + cle) : null;
  if (!lic || (lic.test && env.ACCEPTER_TEST !== 'oui')) return json({ [absente]: false, error: 'license_key not found.' }, 404);
  await expirerSiBesoin(env, lic);
  const m = meta(lic, env);
  const refus = lic.raison === RAISON_FIN ? 'This license key has expired.' : 'This license key is disabled.';

  if (action === 'activate') {
    const nom = String(champs.get('instance_name') || '').slice(0, 64);
    if (!nom) return json({ activated: false, error: 'instance_name is required.' }, 400);
    if (lic.statut !== 'active') return json({ activated: false, error: refus, license_key: infoCle(lic), meta: m }, 400);
    let inst = lic.activations.find((a) => a.name === nom);    // même PC : on réutilise son activation
    if (!inst) {
      if (lic.activations.length >= LIMITE_PC) return json({ activated: false, error: 'This license key has reached the activation limit.', license_key: infoCle(lic), meta: m }, 400);
      inst = { id: crypto.randomUUID(), name: nom, created_at: new Date().toISOString() };
      lic.activations.push(inst);
      await ecrire(env, lic);
    }
    return json({ activated: true, error: null, license_key: infoCle(lic), instance: inst, meta: m });
  }

  const id = String(champs.get('instance_id') || '');
  const inst = lic.activations.find((a) => a.id === id) || null;
  if (action === 'validate') {
    const valide = lic.statut === 'active' && (id === '' || inst !== null);
    return json({ valid: valide, error: valide ? null : (lic.statut !== 'active' ? refus : 'instance not found.'), license_key: infoCle(lic), instance: inst, meta: m });
  }
  // deactivate
  if (!inst) return json({ deactivated: false, error: 'instance not found.', license_key: infoCle(lic), meta: m }, 404);
  lic.activations = lic.activations.filter((a) => a.id !== id);
  await ecrire(env, lic);
  return json({ deactivated: true, error: null, license_key: infoCle(lic), meta: m });
}

// ------------------------------------------------------------ essai gratuit : une fois par PC
// L'application envoie une ou deux empreintes du PC (Windows, carte mère) : illisibles, sans nom ni numéro de série.
// Une empreinte déjà connue rend le temps écoulé depuis le PREMIER lancement : effacer les traces de l'essai sur le PC
// ne le relance plus, et un client qui réinstalle Windows au 3e jour retrouve les jours qui lui restent.
// Seule la date de début est gardée, 3 ans. L'adresse IP ne sert qu'à limiter les nouveaux essais (empreinte du jour, effacée seule).
const ESSAI_GARDE = 3 * 365 * JOUR, ESSAIS_PAR_JOUR = 10;

async function essaiGratuit(requete, env) {
  const brut = await requete.text();
  if (brut.length > 1000) return json({ error: 'too long' }, 413);
  const champs = new URLSearchParams(brut);
  const pc = [...new Set(String(champs.get('pc') || '').split(','))];
  if (pc.length > 2 || !pc.every((p) => /^[0-9a-f]{32}$/.test(p))) return json({ error: 'bad request' }, 400);
  // essai déjà commencé sur le PC avant que le service les retienne : son début est repris
  const declare = Number(champs.get('ecoule') || 0);
  if (!Number.isFinite(declare) || declare < 0) return json({ error: 'bad request' }, 400);

  const maintenant = Date.now();
  const connus = await Promise.all(pc.map(async (p) => Date.parse(await env.LICENCES.get('essai:' + p) || '')));
  const dates = connus.filter((d) => !Number.isNaN(d));
  const debut = Math.min(maintenant, maintenant - Math.min(declare * 1000, 30 * JOUR), ...dates);
  const reponseEssai = () => json({ ecoule: Math.floor((maintenant - debut) / 1000), nouveau: dates.length === 0 });

  const aEcrire = pc.filter((p, i) => !(connus[i] <= debut));   // empreinte inconnue, ou début plus ancien
  if (!aEcrire.length) return reponseEssai();
  const jour = new Date(maintenant).toISOString().slice(0, 10);
  const limite = 'essaiip:' + await empreinte((requete.headers.get('CF-Connecting-IP') || '?') + jour + (env.ADMIN_TOKEN || ''));
  const n = Number(await env.LICENCES.get(limite)) || 0;
  if (n >= ESSAIS_PAR_JOUR) return dates.length ? reponseEssai() : json({ error: 'too many trials' }, 429);
  const fin = Math.max(Math.floor((debut + ESSAI_GARDE) / 1000), Math.floor(maintenant / 1000) + 3600);
  for (const p of aEcrire) await env.LICENCES.put('essai:' + p, new Date(debut).toISOString(), { expiration: fin });
  await env.LICENCES.put(limite, String(n + 1), { expirationTtl: 90000 });
  return reponseEssai();
}

// ------------------------------------------------------------ relais IA du Témoin (Velox Premium)
// Le programme envoie la clé, l'identifiant du PC et la conversation ; le relais vérifie que la clé est active et que
// le PC est bien activé, compte les demandes du jour (cache du Worker : aucune écriture KV, donc gratuit), puis
// transmet à l'IA avec la clé d'API du serveur. Rien n'est gardé ici : ni les questions, ni les réponses.
async function relaisIa(requete, env) {
  if (!env.MISTRAL_API_KEY) return json({ error: "L'IA en ligne de Velox n'est pas encore activée." }, 503);
  let d;
  try { d = JSON.parse(await requete.text()); } catch { return json({ error: 'requête illisible' }, 400); }
  const cle = String(d && d.license_key || '').trim().toUpperCase();
  const lic = formatCle(cle) ? await lire(env, 'lic:' + cle) : null;
  if (!lic || (lic.test && env.ACCEPTER_TEST !== 'oui')) return json({ error: 'Clé Velox Premium introuvable.' }, 403);
  await expirerSiBesoin(env, lic);
  if (lic.statut !== 'active') return json({ error: "Velox Premium n'est plus actif sur cette clé." }, 403);
  // le PC doit être un de ceux activés avec la clé (une clé copiée ailleurs ne donne pas l'IA)
  const instance = String(d.instance_id || '');
  if (!instance || !(lic.activations || []).some((a) => a.id === instance)) return json({ error: "Ce PC n'est plus activé avec cette clé." }, 403);
  const roles = ['system', 'user', 'assistant'];
  const messages = (Array.isArray(d.messages) ? d.messages : []).slice(-40)
    .map((m) => ({ role: roles.includes(m && m.role) ? m.role : 'user', content: String(m && m.content || '') }));
  const taille = messages.reduce((n, m) => n + m.content.length, 0);   // mesurée avant tout découpage : trop long = refusé
  if (!messages.length || taille > 24000) return json({ error: 'demande vide ou trop longue' }, 400);
  // quota du jour, par clé, gardé dans KV (le cache de Cloudflare ne fonctionne pas sur une adresse *.workers.dev :
  // un quota mis en cache n'y serait jamais respecté). Compteur approximatif (KV se propage en quelques secondes) :
  // il protège la facture de l'IA, il n'a pas besoin d'être exact à l'unité.
  const quota = Number(env.IA_QUOTA || 150);
  const marque = 'ia:' + cle + ':' + new Date().toISOString().slice(0, 10);
  const n = Number(await env.LICENCES.get(marque)) || 0;
  if (n >= quota) return json({ error: "Limite du jour atteinte pour l'IA en ligne : elle revient demain." }, 429);
  await env.LICENCES.put(marque, String(n + 1), { expirationTtl: 172800 });
  const rep = await fetch(env.IA_URL || 'https://api.mistral.ai/v1/chat/completions', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Authorization: 'Bearer ' + env.MISTRAL_API_KEY },
    body: JSON.stringify({
      model: env.IA_MODELE || 'mistral-small-latest', messages,
      temperature: Math.min(1.2, Math.max(0, Number(d.temperature) || 0.7)),
      max_tokens: Math.min(700, Math.max(16, Number(d.max_tokens) || 400)),
    }),
  });
  if (!rep.ok) { console.log('ia', rep.status, (await rep.text()).slice(0, 300)); return json({ error: "L'IA en ligne ne répond pas pour l'instant." }, 502); }
  const r = await rep.json();
  const texte = r && r.choices && r.choices[0] && r.choices[0].message ? String(r.choices[0].message.content || '') : '';
  return json({ texte });
}

// ------------------------------------------------------------ page de l'éditeur
// ------------------------------------------------------------ téléchargements (compteurs publics de GitHub)
// Chaque installateur publié a un compteur. Les mises à jour automatiques de Velox comptent aussi (un PC qui se met à jour = 1).
async function statsTelechargements() {
  try {
    const r = await fetch('https://api.github.com/repos/' + DEPOT + '/releases?per_page=100', { headers: { 'User-Agent': 'velox-licences', Accept: 'application/vnd.github+json' } });
    if (!r.ok) return '';
    const versions = (await r.json()).map((v) => ({ tag: v.tag_name, date: (v.published_at || '').slice(0, 10), n: (v.assets || []).filter((a) => /\.exe$/i.test(a.name)).reduce((s, a) => s + (a.download_count || 0), 0) }));
    const total = versions.reduce((s, v) => s + v.n, 0);
    const lignes = versions.slice(0, 8).map((v) => '<tr><td>' + echapper(v.tag) + '</td><td>' + echapper(v.date) + '</td><td style="text-align:right"><b>' + v.n + '</b></td></tr>').join('');
    return '<h2 style="margin-top:8px">Téléchargements</h2><p><b style="font-size:28px">' + total + '</b> au total (' + versions.length + ' versions)</p>' +
      '<table style="border-collapse:collapse;min-width:320px"><tr><th style="text-align:left">Version</th><th style="text-align:left">Publiée</th><th style="text-align:right">Téléchargements</th></tr>' + lignes + '</table>' +
      '<p class="petit">Compteurs de GitHub : installateur téléchargé depuis le site, winget ou la mise à jour automatique de Velox (tes propres installations comptent aussi).</p>';
  } catch (e) { return ''; }
}

async function admin(requete, env) {
  if (!env.ADMIN_TOKEN || env.ADMIN_TOKEN.length < 12) return page('Administration', '<p>La page d\'administration n\'est pas activée (secret ADMIN_TOKEN absent ou trop court).</p>', 403);
  let jeton = '', recherche = '', action = '', cible = '';
  if (requete.method === 'POST') {
    const f = new URLSearchParams(await requete.text());
    jeton = f.get('jeton') || ''; recherche = (f.get('recherche') || '').trim().toLowerCase(); action = f.get('action') || ''; cible = (f.get('cle') || '').toUpperCase();
  }
  const formJeton = '<form method="post"><p><label>Mot de passe de la page<br><input type="password" name="jeton" autocomplete="current-password" style="font-size:1rem;padding:8px;width:100%"></label></p><p><button>Entrer</button></p></form>';
  if (!jeton) return page('Administration', formJeton);
  if (!egal(jeton, env.ADMIN_TOKEN)) return page('Administration', '<p>Mot de passe incorrect.</p>' + formJeton, 403);

  let message = '';
  if (action && formatCle(cible)) {
    const lic = await lire(env, 'lic:' + cible);
    if (lic) {
      const finAvant = lic.fin || '';
      if (action === 'desactiver') { lic.statut = 'disabled'; lic.raison = 'désactivée par l\'éditeur'; }
      if (action === 'reactiver' && !expiree(lic)) { lic.statut = 'active'; lic.raison = ''; }
      if (action === 'liberer') lic.activations = [];
      // clé offerte : +30 jours (à partir d'aujourd'hui si elle est déjà finie) ou à vie ; une clé expirée redevient active
      if ((action === 'prolonger' || action === 'avie') && lic.offerte) {
        lic.fin = action === 'avie' ? '' : new Date(Math.max(Date.now(), Date.parse(lic.fin || '') || Date.now()) + 30 * JOUR).toISOString();
        if (lic.raison === RAISON_FIN) { lic.statut = 'active'; lic.raison = ''; }
      }
      lic.modifiee = new Date().toISOString();
      await ecrire(env, lic);
      if ((lic.fin || '') !== finAvant) {
        if (finAvant) await env.LICENCES.delete('fin:' + finAvant + ':' + lic.cle);
        if (lic.fin) await env.LICENCES.put('fin:' + lic.fin + ':' + lic.cle, '1');
      }
      if (lic.discord) { if (lic.statut === 'active') await roleDiscord(env, lic.discord, true); else await retirerRoleSiPlusRien(env, lic.discord); }
      const noms = { desactiver: 'désactivée', reactiver: lic.statut === 'active' ? 'réactivée' : 'pas réactivée (clé offerte arrivée à sa fin : utilise « +30 jours » ou « À vie »)', liberer: 'PC libérés', prolonger: 'prolongée jusqu\'au ' + dateFr(lic.fin), avie: 'valable à vie' };
      message = '<p><b>Fait :</b> clé ' + echapper(noms[action] || action) + ' (' + echapper(cible) + ').</p>';
      if (!recherche) recherche = cible.toLowerCase();
    }
  }
  const champ = (n, v) => '<input type="hidden" name="' + n + '" value="' + echapper(v) + '">';
  let resultats = '';
  if (action === 'offertes') recherche = 'offertes';
  if (recherche) {
    const cles = [];
    const membre = /^(?:<@!?)?(\d{15,22})>?$/.exec(recherche);
    if (formatCle(recherche.toUpperCase())) cles.push(recherche.toUpperCase());
    else if (membre) cles.push(...JSON.parse(await env.LICENCES.get('discord:' + membre[1]) || '[]'));   // identifiant ou mention Discord
    else if (recherche === 'offertes') {
      const liste = await env.LICENCES.list({ prefix: 'off:', limit: 100 });
      for (const k of liste.keys) cles.push(k.name.slice(4));
    } else {
      const liste = await env.LICENCES.list({ prefix: 'mail:' + recherche + ':', limit: 100 });
      for (const k of liste.keys) cles.push(k.name.split(':').pop());
    }
    for (const c of cles) {
      const lic = await lire(env, 'lic:' + c);
      if (!lic) continue;
      const avis = lic.discord ? await lire(env, 'avis:' + lic.discord) : null;
      const details = [lic.nom, lic.email, lic.creee.slice(0, 10)].filter(Boolean).map(echapper).join(' · ') + (lic.test ? ' · TEST' : '') +
        (lic.discord ? '<br>Discord : ' + echapper(lic.discord) + (avis ? ' · avis ' + avis.note + '/5 le ' + echapper(dateFr(avis.date)) : ' · pas encore d\'avis') : '') +
        (lic.offerte ? '<br>Offerte (' + echapper(lic.offerte) + ') · ' + (lic.fin ? (expiree(lic) ? 'finie le ' : 'jusqu\'au ') + echapper(dateFr(lic.fin)) : 'à vie') : '');
      const bouton = (a, t) => '<form method="post" style="display:inline">' + champ('jeton', jeton) + champ('recherche', recherche) + champ('action', a) + champ('cle', lic.cle) + '<button style="margin:4px 6px 0 0">' + t + '</button></form>';
      resultats += '<div style="border:1px solid var(--bord);background:var(--carte);padding:12px;margin:10px 0"><div class="cle" style="font-size:1rem;margin:0 0 8px">' + echapper(lic.cle) + '</div>' +
        '<div class="petit">' + details + '<br>État : ' + echapper(lic.statut) + (lic.raison ? ' (' + echapper(lic.raison) + ')' : '') +
        ' · PC : ' + lic.activations.length + '/' + LIMITE_PC + (lic.activations.length ? ' (' + lic.activations.map((a) => echapper(a.name)).join(', ') + ')' : '') + '</div>' +
        (lic.statut === 'active' ? bouton('desactiver', 'Désactiver') : bouton('reactiver', 'Réactiver')) + bouton('liberer', 'Libérer les PC') +
        (lic.offerte ? bouton('prolonger', '+30 jours') + (lic.fin ? bouton('avie', 'À vie') : '') : '') + '</div>';
    }
    if (!resultats) resultats = '<p>Aucune clé trouvée pour « ' + echapper(recherche) + ' ».</p>';
  }
  const formRecherche = '<form method="post">' + champ('jeton', jeton) + '<p><label>E-mail de l\'acheteur, clé, ou identifiant Discord du membre<br><input name="recherche" value="' + echapper(recherche === 'offertes' ? '' : recherche) + '" style="font-size:1rem;padding:8px;width:100%"></label></p><p><button>Chercher</button></p></form>' +
    '<form method="post">' + champ('jeton', jeton) + champ('action', 'offertes') + '<button>Voir les clés offertes</button></form>' +
    '<p class="petit">Identifiant Discord : clic droit sur le membre → « Copier l\'identifiant » (mode développeur de Discord).</p>';
  // Discord : installer (ou mettre à jour) les commandes du bot
  let listeErreurs = '';
  if (action === 'erreurs') {
    const liste = await env.LICENCES.list({ prefix: 'err:', limit: 1000 });
    const dernieres = liste.keys.map((k) => k.name).sort().reverse().slice(0, 40);
    for (const k of dernieres) {
      const e = await lire(env, k);
      if (e) listeErreurs += '<div style="border:1px solid var(--bord);background:var(--carte);padding:12px;margin:10px 0"><div class="petit">' + echapper(dateFr(e.date)) + ' · Velox ' + echapper(e.version) + '</div><pre style="white-space:pre-wrap;margin:8px 0 0">' + echapper(e.texte) + '</pre></div>';
    }
    listeErreurs = '<h2>Rapports d\'erreurs (' + liste.keys.length + (liste.list_complete ? '' : '+') + ')</h2>' + (listeErreurs || '<p>Aucun rapport reçu.</p>');
  }
  const formErreurs = '<form method="post" style="margin-top:12px">' + champ('jeton', jeton) + champ('action', 'erreurs') + '<button>Voir les rapports d\'erreurs</button></form>';
  if (action === 'commandes-discord') message = '<p><b>Discord :</b> ' + echapper(await installerCommandes(env)) + '</p>';
  if (action === 'annoncer-version') message = '<p><b>Annonce :</b> ' + echapper(await annoncerVersion(env, true)) + '</p>';
  if (action === 'organiser-discord') message = '<p><b>Serveur Discord :</b></p><pre style="white-space:pre-wrap">' + echapper(await organiserServeur(env)) + '</pre>';
  if (action === 'logo-discord') message = '<p><b>Logo Discord :</b></p><pre style="white-space:pre-wrap">' + echapper(await changerLogo(env)) + '</pre>';
  const formDiscord = env.DISCORD_APP_ID ? '<form method="post" style="margin-top:24px">' + champ('jeton', jeton) + champ('action', 'commandes-discord') + '<button>Installer les commandes Discord</button></form>' +
    (env.DISCORD_GUILD_ID ? '<form method="post" style="margin-top:12px">' + champ('jeton', jeton) + champ('action', 'organiser-discord') + '<button>Organiser le serveur Discord</button>' +
      '<p class="petit">Range les salons en catégories, crée les règles, la bienvenue, les rôles à choisir et les messages Premium. Rien n\'est supprimé ; tu peux recliquer sans risque (ça met à jour au lieu de dupliquer).</p></form>' +
      '<form method="post" style="margin-top:12px">' + champ('jeton', jeton) + champ('action', 'logo-discord') + '<button>Mettre le nouveau logo Velox</button>' +
      '<p class="petit">Change l\'icône du serveur, la photo du bot et l\'icône de l\'application Discord.</p></form>' +
      '<form method="post" style="margin-top:12px">' + champ('jeton', jeton) + champ('action', 'annoncer-version') + '<button>Annoncer la dernière version maintenant</button>' +
      '<p class="petit">Normalement automatique (toutes les heures, avec le déclencheur Cron) : à utiliser pour réannoncer à la main.</p></form>' : '') : '';
  return page('Administration', message + (await statsTelechargements()) + formRecherche + formErreurs + resultats + listeErreurs + formDiscord);
}

// ------------------------------------------------------------ Discord
// Le bot ne lit aucun message : Discord envoie seulement les commandes « / » à cette adresse, signées (Ed25519).
// Les clés ne sont montrées qu'à la personne concernée (réponse privée ou message privé), jamais dans un salon.
const API_DISCORD = 'https://discord.com/api/v10';
const EPHEMERE = 64, ADMINISTRATEUR = 8n;
const hexOctets = (h) => new Uint8Array((h.match(/../g) || []).map((x) => parseInt(x, 16)));

async function signatureDiscord(requete, corps, env) {
  const sig = requete.headers.get('X-Signature-Ed25519') || '', ts = requete.headers.get('X-Signature-Timestamp') || '';
  if (!env.DISCORD_PUBLIC_KEY || !/^[0-9a-f]{128}$/i.test(sig) || !/^\d+$/.test(ts)) return false;
  if (Math.abs(Date.now() / 1000 - Number(ts)) > 300) return false;
  for (const nom of ['Ed25519', 'NODE-ED25519']) {
    try {
      const algo = nom === 'Ed25519' ? { name: 'Ed25519' } : { name: nom, namedCurve: nom };
      const k = await crypto.subtle.importKey('raw', hexOctets(env.DISCORD_PUBLIC_KEY), algo, false, ['verify']);
      return await crypto.subtle.verify(algo, k, hexOctets(sig), enc(ts + corps));
    } catch (e) { /* algorithme suivant */ }
  }
  return false;
}

function reponse(contenu, options = {}) {
  return json({ type: 4, data: Object.assign({ flags: EPHEMERE, allowed_mentions: { parse: [] } }, typeof contenu === 'string' ? { content: contenu } : contenu, options) });
}

const MAGENTA = 0xff2bd6;
function carteCle(lic, titre) {
  return {
    title: titre, color: MAGENTA,
    description: 'Ta clé **' + PRODUIT + '** :\n```' + lic.cle + '```\nDans Velox : onglet **Premium**, bouton **« J\'ai une clé »**, puis colle-la. Elle marche sur ' + LIMITE_PC + ' PC.' +
      (lic.fin ? '\n\n' + (expiree(lic) ? 'Clé offerte terminée le **' : 'Clé offerte valable jusqu\'au **') + dateFr(lic.fin) + '**.' : ''),
    footer: { text: 'Garde-la pour toi : elle ne sera jamais demandée par le support.' },
  };
}

async function discord(requete, env, ctx) {
  const corps = await requete.text();
  if (!await signatureDiscord(requete, corps, env)) return new Response('signature invalide', { status: 401 });
  const i = JSON.parse(corps);
  if (i.type === 1) return json({ type: 1 });                        // vérification de l'adresse par Discord
  if (i.type !== 2 && i.type !== 3) return reponse('Action inconnue.');
  const membre = i.member || {}, utilisateur = membre.user || i.user || {};
  const id = String(utilisateur.id || '');
  if (!/^\d{15,22}$/.test(id)) return reponse('Utilisateur inconnu.');
  // type 2 : commande « / » ; type 3 : bouton d'un message du bot (seulement les boutons connus)
  const bouton = i.type === 3 ? String((i.data && i.data.custom_id) || '') : '';
  const nom = i.type === 2 ? ((i.data && i.data.name) || '') : (['premium', 'ma-cle', 'telecharger', 'essai'].includes(bouton) ? bouton : '');
  if (bouton.startsWith('role:')) return await basculerRole(env, i, id, bouton.slice(5));

  if (nom === 'premium') {
    if (!env.LIEN_PAIEMENT) return reponse('La boutique n\'est pas encore ouverte. Reste connecté au salon des annonces !');
    // référence de l'achat : l'identifiant Discord (pour envoyer la clé ici) + un nombre au hasard
    const ref = 'discord_' + id + '_' + hex(crypto.getRandomValues(new Uint8Array(8)));
    const lien = env.LIEN_PAIEMENT + (env.LIEN_PAIEMENT.includes('?') ? '&' : '?') + 'client_reference_id=' + ref;
    return reponse({
      embeds: [{
        title: PRODUIT + ' · ' + PRIX, color: MAGENTA,
        description: 'Tous les outils de pro débloqués d\'un coup : Studio son avec Pas boostés, mode jeu automatique, preuve en FPS, gardien en temps réel, sauvegarde automatique…\n\n' +
          '• Paiement sécurisé par **Stripe**, **sans engagement** : tu arrêtes quand tu veux\n• Ta clé arrive ici **en message privé** juste après le paiement\n• Valable sur ' + LIMITE_PC + ' PC tant que l\'abonnement est actif\n• Rétractation possible pendant 14 jours',
      }],
      components: [{ type: 1, components: [{ type: 2, style: 5, label: 'S\'abonner · ' + PRIX_COURT, url: lien }, { type: 2, style: 5, label: 'Voir le site', url: SITE }] }],
    });
  }

  if (nom === 'ma-cle') {
    const liste = JSON.parse(await env.LICENCES.get('discord:' + id) || '[]');
    if (liste.length === 0) return reponse('Aucune clé liée à ton compte Discord. Si tu as acheté sur le site, ta clé t\'a été montrée juste après le paiement. Si tu ne l\'as plus, écris à ' + CONTACT + '.');
    const embeds = [];
    for (const c of liste.slice(-5)) {
      const lic = await lire(env, 'lic:' + c);
      if (lic) await expirerSiBesoin(env, lic);
      if (lic) embeds.push(carteCle(lic, lic.statut === 'active' ? 'Ta clé Premium' : 'Clé désactivée (' + (lic.raison || lic.statut) + ')'));
    }
    const gestion = env.LIEN_GESTION ? [{ type: 1, components: [{ type: 2, style: 5, label: 'Gérer ou résilier mon abonnement', url: env.LIEN_GESTION }] }] : [];
    return reponse({ embeds, components: gestion });
  }

  if (nom === 'telecharger') return reponse(await carteTelechargement(env));

  if (nom === 'essai') {
    return reponse({
      embeds: [{
        title: '🎁 Essai gratuit de Velox Premium · 7 jours', color: OR,
        description: 'L\'essai est **intégré à Velox**, sans carte bancaire et sans inscription :\n\n1. Télécharge **Velox** ici (bouton ci-dessous) et installe-le\n2. Onglet **Premium**\n3. Clique sur **« Essayer gratuitement 7 jours »**\n\nTous les outils Premium sont débloqués tout de suite. L\'essai se lance **une fois par PC**, avec Internet. Ça te plaît ? Garde-les avec `/premium` (' + PRIX_COURT + ', sans engagement).',
      }],
      components: [{ type: 1, components: [{ type: 2, style: 1, label: 'Télécharger Velox', emoji: { name: '⬇️' }, custom_id: 'telecharger' }, { type: 2, style: 3, label: 'S\'abonner', custom_id: 'premium' }] }],
    });
  }

  if (nom === 'score') {
    const code = String(((i.data.options || []).find((o) => o.name === 'code') || {}).value || '').trim();
    const s = lireCodeJoueur(code);
    if (!s) return reponse('Code invalide. Dans Velox : **QG Gamer → « Partager sur Discord »** copie ton code, puis tape `/score` ici et colle-le (Ctrl+V).');
    const rang = rangJeu(s.niveau), pseudo = utilisateur.global_name || utilisateur.username || 'Joueur';
    // réponse publique : tout le salon voit la carte
    return json({ type: 4, data: { allowed_mentions: { parse: [] }, embeds: [{
      author: { name: pseudo + ' · profil Gamer Velox' },
      title: rang.emoji + ' Rang ' + rang.nom + ' · niveau ' + s.niveau, color: rang.couleur,
      description: barre(s.avancement) + '\n',
      fields: [
        { name: '⚡ XP', value: s.xp.toLocaleString('fr-FR'), inline: true },
        { name: '🏆 Succès', value: s.succes + ' / ' + s.total, inline: true },
        { name: '🔥 Meilleure série', value: s.serie + ' jour' + (s.serie > 1 ? 's' : ''), inline: true },
        { name: '🎯 Défis réussis', value: String(s.defis), inline: true },
        { name: '📈 Prochain rang', value: rang.suivant ? rang.suivant + ' au niveau ' + rang.niveauSuivant : 'Rang maximum !', inline: true },
      ],
      footer: { text: 'Toi aussi : QG Gamer → « Partager sur Discord », puis /score' } }] } });
  }

  if (nom === 'planete') return await commandePlanete(env, i, id, utilisateur);
  if (nom === 'classement-planetes') return reponse({ embeds: [await carteClassement(env, semaineIso(new Date()), false)] }, { flags: 0 });

  if (nom === 'avis') return await donnerAvis(env, i, id, utilisateur, ctx);

  if (nom === 'cle-offerte') {
    // réservé aux administrateurs du serveur (vérifié ici, pas seulement par Discord)
    let droits = 0n;
    try { droits = BigInt(membre.permissions || '0'); } catch (e) { droits = 0n; }
    // seulement sur TON serveur (DISCORD_GUILD_ID) : même si le bot était ajouté ailleurs, personne d'autre ne peut créer de clés
    if (!env.DISCORD_GUILD_ID || i.guild_id !== env.DISCORD_GUILD_ID) return reponse('Commande réservée au serveur officiel de Velox.');
    if ((droits & ADMINISTRATEUR) !== ADMINISTRATEUR) return reponse('Commande réservée aux administrateurs du serveur.');
    const opts = (i.data.options || []);
    const cible = String((opts.find((o) => o.name === 'membre') || {}).value || '');
    const raison = String((opts.find((o) => o.name === 'raison') || {}).value || 'clé offerte').slice(0, 100);
    const optDuree = opts.find((o) => o.name === 'duree');
    if (!/^\d{15,22}$/.test(cible)) return reponse('Membre inconnu.');
    if (!optDuree) return reponse('Choisis une durée. Si l\'option « duree » n\'apparaît pas, clique sur « Installer les commandes Discord » dans la page /admin du service de licences.');
    const duree = Number(optDuree.value);
    if (!DUREES.includes(duree)) return reponse('Durée inconnue (7, 30, 90, 365 jours ou à vie).');
    const u = ((i.data.resolved || {}).users || {})[cible] || {};
    const pseudo = String(u.global_name || u.username || 'Membre Discord').slice(0, 64);
    // Discord attend une réponse en moins de 3 secondes : on répond tout de suite « en cours… », puis on crée la clé,
    // on donne le rôle, on envoie le message privé, et on remplace la réponse par le résultat.
    const travail = (async () => {
      const lic = {
        cle: crypto.randomUUID().toUpperCase(), statut: 'active', raison: '', email: '', nom: pseudo, session: '', paiement: '', ref: '',
        montant: 0, devise: 'eur', test: false, offerte: raison, offertePar: id, creee: new Date().toISOString(), activations: [],
        fin: duree ? new Date(Date.now() + duree * JOUR).toISOString() : '',
      };
      await ecrire(env, lic);
      await env.LICENCES.put('off:' + lic.cle, '1');
      if (lic.fin) await env.LICENCES.put('fin:' + lic.fin + ':' + lic.cle, '1');
      const envoyee = await donnerSurDiscord(env, cible, lic, 'offerte');
      const texte = 'Clé offerte à <@' + cible + '> ' + (duree ? 'pour ' + nomDuree(duree) + ', jusqu\'au ' + dateFr(lic.fin) : 'à vie') + ' (' + raison + ').' +
        (envoyee ? ' Elle lui a été envoyée en message privé.' : ' Ses messages privés sont fermés : voici la clé à lui transmettre toi-même :\n```' + lic.cle + '```') +
        '\nPour la prolonger ou l\'arrêter : page /admin, recherche « ' + cible + ' ».';
      await modifierReponse(env, i.token, texte);
    })().catch((e) => console.log('cle-offerte', e));
    if (ctx && ctx.waitUntil) { ctx.waitUntil(travail); return json({ type: 5, data: { flags: EPHEMERE } }); }
    await travail;
    return json({ type: 5, data: { flags: EPHEMERE } });
  }
  return reponse('Commande inconnue.');
}

// ------------------------------------------------------------ /telecharger : l'installateur directement, sans passer par le site
// Le fichier (plus de 40 Mo) ne peut pas être envoyé dans Discord (limite d'envoi des serveurs) : le bot donne le lien direct
// vers l'installateur de la dernière version publiée sur GitHub. Un clic lance le téléchargement, sans page web à parcourir.
// La version est demandée à GitHub au plus toutes les 10 minutes ; si GitHub ne répond pas, la dernière connue est gardée.
async function derniereVersion(env) {
  let cache = null;
  try { cache = JSON.parse(await env.LICENCES.get('telechargement') || 'null'); } catch (e) { cache = null; }
  if (cache && Date.now() - cache.lu < 10 * 60000) return cache;
  try {
    const r = await fetch('https://api.github.com/repos/' + DEPOT + '/releases/latest', { headers: { 'User-Agent': 'velox-licences', Accept: 'application/vnd.github+json' } });
    if (r.ok) {
      const rel = await r.json(), version = String(rel.tag_name || '').replace(/^v/i, '');
      const fichiers = rel.assets || [];
      const exe = fichiers.find((a) => a.name === 'Velox-Setup-' + version + '.exe') || fichiers.find((a) => a.name === 'NettoyagePC-Setup-' + version + '.exe');
      const lien = exe ? String(exe.browser_download_url || '') : '';
      // seulement un fichier de ce dépôt (jamais un lien venu d'ailleurs)
      if (/^[\d.]+$/.test(version) && lien.startsWith('https://github.com/' + DEPOT + '/releases/download/')) {
        const sha = /^sha256:([0-9a-f]{64})$/i.exec(String(exe.digest || ''));
        const info = { version, url: lien, nom: exe.name, taille: Number(exe.size) || 0, sha256: sha ? sha[1].toLowerCase() : '', lu: Date.now() };
        await env.LICENCES.put('telechargement', JSON.stringify(info));
        return info;
      }
    }
  } catch (e) { console.log('github', e); }
  return cache;
}

async function carteTelechargement(env) {
  const v = await derniereVersion(env);
  if (!v) return { content: 'GitHub ne répond pas pour le moment : réessaie dans une minute avec `/telecharger`.' };
  const mo = v.taille ? ' · ' + (v.taille / 1048576).toFixed(1).replace('.', ',') + ' Mo' : '';
  return {
    embeds: [{
      title: '⬇️ Velox ' + v.version, color: VIOLET,
      description: 'Gratuit, sans pub · Windows 10 et 11' + mo + '\n\n' +
        '1. Clique sur **Télécharger** : le fichier `' + v.nom + '` arrive directement, sans passer par le site.\n' +
        '2. Ouvre-le et suis l\'installation.\n3. Déjà installé ? Velox se met à jour tout seul.' +
        (v.sha256 ? '\n\nEmpreinte SHA256 :\n`' + v.sha256 + '`' : ''),
      footer: { text: 'Fichier officiel, publié sur GitHub par l\'éditeur de Velox' } }],
    components: [{ type: 1, components: [{ type: 2, style: 5, label: 'Télécharger Velox ' + v.version, emoji: { name: '⬇️' }, url: v.url }] }],
  };
}

// ------------------------------------------------------------ /avis : avis des membres Premium et des testeurs
// Réservé aux membres qui ont (ou ont eu) une clé liée à leur compte Discord : achat ou clé offerte. Un avis par membre :
// le refaire remplace le précédent (le message du salon est modifié). L'origine est toujours affichée (« clé offerte »).
const ETOILES = (n) => '★'.repeat(n) + '☆'.repeat(5 - n);
const COULEURS_NOTE = [0, 0xe74c3c, 0xe67e22, 0xf1c40f, 0x9bd65c, 0x2ecc71];

async function donnerAvis(env, i, id, utilisateur, ctx) {
  if (!env.DISCORD_GUILD_ID || i.guild_id !== env.DISCORD_GUILD_ID) return reponse('Les avis se donnent sur le serveur officiel de Velox.');
  const opts = (i.data && i.data.options) || [];
  const note = Number((opts.find((o) => o.name === 'note') || {}).value);
  // liens retirés (pas de pub ni de lien piégé dans les avis), espaces ramenés à un seul, 1000 caractères au plus
  const texte = String((opts.find((o) => o.name === 'commentaire') || {}).value || '')
    .replace(/(?:https?:\/\/|www\.|discord\.gg\/)\S+/gi, '[lien retiré]').replace(/[ \t]+/g, ' ').replace(/\n{3,}/g, '\n\n').trim().slice(0, 1000);
  if (!Number.isInteger(note) || note < 1 || note > 5) return reponse('Choisis une note de 1 à 5.');
  if (texte.length < 20) return reponse('Ton commentaire est trop court : dis en une ou deux phrases ce que tu aimes ou ce qui manque (20 caractères au moins).');
  const cles = JSON.parse(await env.LICENCES.get('discord:' + id) || '[]');
  const lics = [];
  for (const c of cles) { const l = await lire(env, 'lic:' + c); if (l && !l.test) lics.push(l); }
  if (!lics.some((l) => l.offerte || !['remboursée', 'contestée'].includes(l.raison))) lics.length = 0;   // seulement des achats remboursés : pas d'avis vérifié
  if (lics.length === 0) return reponse('Les avis vérifiés sont réservés aux membres qui ont utilisé Velox Premium (abonnement ou clé offerte). Essaie-le 7 jours avec `/essai`, puis abonne-toi avec `/premium` : tu pourras ensuite donner ton avis.');
  const etat = JSON.parse(await env.LICENCES.get('serveur') || '{}');
  const salon = /^\d{15,22}$/.test(env.DISCORD_SALON_AVIS || '') ? env.DISCORD_SALON_AVIS : ((etat.salons || {}).avis || '');
  if (!salon) return reponse('Le salon des avis n\'est pas encore prêt. Préviens le staff (page /admin → « Organiser le serveur Discord »).');
  // un achat remboursé ou contesté ne donne pas la mention « Abonné Premium »
  const achat = lics.some((l) => !l.offerte && !['remboursée', 'contestée'].includes(l.raison)), offerte = lics.some((l) => l.offerte);
  const origine = achat ? 'Abonné Premium' + (offerte ? ' · a aussi reçu une clé offerte' : '') : 'Testeur · a reçu une clé Premium offerte';
  const pseudo = String(utilisateur.global_name || utilisateur.username || 'Membre').slice(0, 64);
  const maintenant = new Date().toISOString();
  const contenu = { allowed_mentions: { parse: [] }, embeds: [{
    author: { name: pseudo }, title: ETOILES(note) + '  ' + note + '/5', color: COULEURS_NOTE[note], description: texte,
    footer: { text: origine + ' · avis vérifié par le bot Velox' }, timestamp: maintenant }] };
  const travail = (async () => {
    const ancien = await lire(env, 'avis:' + id);
    let m = null;
    if (ancien && ancien.canal === salon && ancien.message) m = await appelDiscord(env, 'PATCH', '/channels/' + salon + '/messages/' + ancien.message, contenu);
    if (!m) m = await appelDiscord(env, 'POST', '/channels/' + salon + '/messages', contenu);
    if (!m || !m.id) { await modifierReponse(env, i.token, 'Impossible de publier ton avis pour le moment (le bot n\'a pas accès au salon). Réessaie plus tard ou préviens le staff.'); return; }
    await env.LICENCES.put('avis:' + id, JSON.stringify({ note, texte, date: maintenant, canal: salon, message: m.id, origine: achat ? 'achat' : 'offerte' }));
    await modifierReponse(env, i.token, (ancien ? 'Ton avis est mis à jour' : 'Merci ! Ton avis est publié') + ' dans <#' + salon + '>. Tu peux le modifier à tout moment avec `/avis`.');
  })().catch((e) => console.log('avis', e));
  if (ctx && ctx.waitUntil) ctx.waitUntil(travail); else await travail;
  return json({ type: 5, data: { flags: EPHEMERE } });
}

/** Remplace la réponse « en cours… » d'une commande (jeton de l'interaction, valable 15 minutes ; pas besoin du jeton du bot). */
async function modifierReponse(env, jeton, texte) {
  try {
    await fetch(API_DISCORD + '/webhooks/' + env.DISCORD_APP_ID + '/' + jeton + '/messages/@original', {
      method: 'PATCH', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ content: texte, allowed_mentions: { parse: [] } }),
    });
  } catch (e) { console.log('discord réponse', e); }
}

async function appelDiscord(env, methode, chemin, corps) {
  if (!env.DISCORD_BOT_TOKEN) return null;
  try {
    const r = await fetch(API_DISCORD + chemin, {
      method: methode, headers: { Authorization: 'Bot ' + env.DISCORD_BOT_TOKEN, 'Content-Type': 'application/json', 'X-Audit-Log-Reason': 'Velox Premium' },
      body: corps === undefined ? undefined : JSON.stringify(corps),
    });
    if (!r.ok) { console.log('discord', methode, chemin, r.status); return null; }
    return r.status === 204 ? {} : await r.json();
  } catch (e) { console.log('discord', e); return null; }
}

async function roleDiscord(env, id, donner) {
  if (!env.DISCORD_GUILD_ID || !env.DISCORD_ROLE_PREMIUM) return;
  await appelDiscord(env, donner ? 'PUT' : 'DELETE', '/guilds/' + env.DISCORD_GUILD_ID + '/members/' + id + '/roles/' + env.DISCORD_ROLE_PREMIUM);
}

/** Lie la clé au compte Discord, donne le rôle Premium et envoie la clé en message privé (vrai si le message est parti). */
async function donnerSurDiscord(env, id, lic, origine) {
  lic.discord = id; await ecrire(env, lic);
  const liste = JSON.parse(await env.LICENCES.get('discord:' + id) || '[]');
  if (!liste.includes(lic.cle)) { liste.push(lic.cle); await env.LICENCES.put('discord:' + id, JSON.stringify(liste)); }
  await roleDiscord(env, id, true);
  const canal = await appelDiscord(env, 'POST', '/users/@me/channels', { recipient_id: id });
  if (!canal || !canal.id) return false;
  const titre = origine === 'offerte' ? 'Tu as reçu une clé Velox Premium !' : 'Merci pour ton achat !';
  const embeds = [carteCle(lic, titre)];
  if (origine === 'offerte') embeds.push({ title: '⭐ Ton avis nous intéresse', color: OR,
    description: 'Après quelques jours d\'utilisation, donne ton **avis honnête** avec `/avis` sur le serveur Velox : une note de 1 à 5 et ce que tu en penses.\n\n' +
      'Positif ou négatif, il est publié tel quel, avec la mention « clé offerte ». Tu n\'es pas obligé d\'en donner un pour garder ta clé.' });
  return !!await appelDiscord(env, 'POST', '/channels/' + canal.id + '/messages', { embeds, allowed_mentions: { parse: [] } });
}

// ------------------------------------------------------------ /score : code de joueur copié depuis Velox
const RANGS_JEU = [
  { nom: 'Bronze', niveau: 1, couleur: 0xe8a060, emoji: '🥉' }, { nom: 'Argent', niveau: 5, couleur: 0xecf2fa, emoji: '🥈' },
  { nom: 'Or', niveau: 10, couleur: 0xffde66, emoji: '🥇' }, { nom: 'Platine', niveau: 15, couleur: 0x96fff0, emoji: '💠' },
  { nom: 'Diamant', niveau: 20, couleur: 0x8cd2ff, emoji: '💎' }, { nom: 'Légende', niveau: 30, couleur: 0xff2bd6, emoji: '👑' },
];
function rangJeu(niveau) {
  let k = 0; RANGS_JEU.forEach((r, j) => { if (niveau >= r.niveau) k = j; });
  const s = RANGS_JEU[k + 1];
  return Object.assign({}, RANGS_JEU[k], { suivant: s ? s.nom : '', niveauSuivant: s ? s.niveau : 0 });
}
/** Même contrôle que Velox (Succes.Controle) : FNV-1a 32 bits de « velox|corps », 6 premiers chiffres hexadécimaux. */
function controleJoueur(corps) {
  let h = 2166136261;
  for (const o of enc('velox|' + corps)) { h ^= o; h = Math.imul(h, 16777619) >>> 0; }
  return h.toString(16).padStart(8, '0').slice(0, 6);
}
function lireCodeJoueur(code) {
  const m = /^VLX1-(\d{1,4})-(\d{1,8})-(\d{1,3})-(\d{1,3})-(\d{1,4})-(\d{1,6})-([0-9a-f]{6})$/i.exec(code || '');
  if (!m) return null;
  const corps = m.slice(1, 7).join('-');
  if (controleJoueur(corps) !== m[7].toLowerCase()) return null;
  const [niveau, xp, succes, total, serie, defis] = m.slice(1, 7).map(Number);
  if (niveau < 1 || succes > total || total > 200) return null;
  const r = rangJeu(niveau);
  const avancement = r.niveauSuivant ? Math.min(1, (niveau - r.niveau) / (r.niveauSuivant - r.niveau)) : 1;
  return { niveau, xp, succes, total, serie, defis, avancement };
}
const barre = (x) => '`' + '█'.repeat(Math.round(x * 16)) + '░'.repeat(16 - Math.round(x * 16)) + '` ' + Math.round(x * 100) + ' % vers le rang suivant';

// ------------------------------------------------------------ 5.32 : /planete et classement de la semaine
// Code copié depuis Velox (page Planète → « Partager ma planète ») : « VLP1-palier-énergie-série-vitalité-contrôle ».
// Le code ne contient rien de personnel. Le contrôle évite les fautes de frappe (il n'empêche pas un tricheur
// décidé : le classement est un jeu, sans lot). L'énergie doit correspondre au palier, comme dans Velox.
const PALIERS_PLANETE = ['Jeune planète', 'Rivières', 'Prairies fleuries', 'Village', 'Lune', 'Anneaux', 'Planète légendaire', 'Comète', 'Cité lumineuse', 'Forêt ancienne',
  'Satellite', 'Phare', 'Aurores éternelles', 'Troisième lune', 'Nébuleuse', 'Montgolfières', 'Étoile compagne', 'Ceinture d\'astéroïdes', 'Arc-en-ciel', 'Planète mythique'];
const SEUILS_PLANETE = [0, 40, 120, 250, 450, 750, 1200, 1500, 1850, 2250, 2700, 3200, 3750, 4350, 5000, 5700, 6450, 7250, 8100, 9000];
const seuilPlanete = (n) => n <= 20 ? SEUILS_PLANETE[n - 1] : 9000 + (n - 20) * 1000;
const nomPalier = (n) => n <= 20 ? PALIERS_PLANETE[n - 1] : 'Planète de légende';
function lireCodePlanete(code) {
  const m = /^VLP1-(\d{1,2})-(\d{1,6})-(\d{1,4})-(\d{1,3})-([0-9a-f]{6})$/i.exec(code || '');
  if (!m) return null;
  const corps = m.slice(1, 5).join('-');
  if (controleJoueur('planete|' + corps) !== m[5].toLowerCase()) return null;
  const [palier, energie, serie, vitalite] = m.slice(1, 5).map(Number);
  if (palier < 1 || palier > 99 || vitalite > 100) return null;
  if (energie < seuilPlanete(palier) || (palier < 99 && energie >= seuilPlanete(palier + 1))) return null;
  return { palier, energie, serie, vitalite };
}
/** Semaine ISO « 2026-W51 » (du lundi au dimanche, heure UTC). */
function semaineIso(d) {
  const t = new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate()));
  t.setUTCDate(t.getUTCDate() + 3 - ((t.getUTCDay() + 6) % 7));   // jeudi de la même semaine
  const annee = t.getUTCFullYear();
  const n = 1 + Math.floor((t - Date.UTC(annee, 0, 1)) / (7 * 86400000));
  return annee + '-W' + String(n).padStart(2, '0');
}
/** Pseudo affichable : sans mise en forme Discord, sans mention, sans lien, 32 caractères au plus. */
function pseudoPropre(u) {
  let p = String(u.global_name || u.username || 'Joueur').normalize('NFKC');
  p = p.replace(/https?:\/\/\S+|discord\.gg\/\S+/gi, '').replace(/[\u0000-\u001f​-‏‪-‮⁦-⁩]/g, '').replace(/[*_~`|>#@\\[\]()<]/g, '').replace(/\s+/g, ' ').trim();
  return (p || 'Joueur').slice(0, 32);
}
async function commandePlanete(env, i, id, utilisateur) {
  const code = String(((i.data.options || []).find((o) => o.name === 'code') || {}).value || '').trim();
  const p = lireCodePlanete(code);
  if (!p) return reponse('Code invalide. Dans Velox : page **Planète → « Partager ma planète »** copie ton code, puis tape `/planete` ici et colle-le (Ctrl+V).');
  const pseudo = pseudoPropre(utilisateur), semaine = semaineIso(new Date());
  // classement de la semaine : on garde le meilleur code de chaque membre
  const cle = 'plan:' + semaine + ':' + id;
  const avant = await lire(env, cle);
  if (!avant || p.energie >= avant.energie) await env.LICENCES.put(cle, JSON.stringify(Object.assign({ pseudo, date: new Date().toISOString() }, p)), { expirationTtl: 21 * 86400 });
  const suivant = p.palier < 99 ? seuilPlanete(p.palier + 1) : 0;
  const avance = suivant ? Math.min(1, (p.energie - seuilPlanete(p.palier)) / (suivant - seuilPlanete(p.palier))) : 1;
  return json({ type: 4, data: { allowed_mentions: { parse: [] }, embeds: [{
    author: { name: pseudo + ' · planète Velox' },
    title: '🪐 Palier ' + p.palier + ' · ' + nomPalier(p.palier), color: p.vitalite >= 70 ? 0x3df5ff : p.vitalite >= 40 ? 0xffb547 : 0xff5c7a,
    description: '`' + '█'.repeat(Math.round(avance * 16)) + '░'.repeat(16 - Math.round(avance * 16)) + '` ' + (suivant ? Math.round(avance * 100) + ' % vers ' + nomPalier(p.palier + 1) : 'Palier maximum !'),
    fields: [
      { name: '✨ Énergie', value: p.energie.toLocaleString('fr-FR'), inline: true },
      { name: '💚 Vitalité', value: p.vitalite + ' / 100', inline: true },
      { name: '🔥 Série', value: p.serie + ' jour' + (p.serie > 1 ? 's' : '') + ' en forme', inline: true },
    ],
    footer: { text: 'Classement de la semaine : /classement-planetes · Toi aussi : Velox → Planète → « Partager ma planète »' } }] } });
}
async function carteClassement(env, semaine, finale) {
  const liste = await env.LICENCES.list({ prefix: 'plan:' + semaine + ':', limit: 1000 });
  const joueurs = [];
  for (const k of liste.keys) { const j = await lire(env, k.name); if (j) joueurs.push(j); }
  joueurs.sort((a, b) => b.energie - a.energie || b.serie - a.serie);
  const medailles = ['🥇', '🥈', '🥉'];
  const lignes = joueurs.slice(0, 10).map((j, n) => (medailles[n] || '**' + (n + 1) + '.**') + ' ' + pseudoPropre({ global_name: j.pseudo }) + ' — palier ' + j.palier + ' (' + nomPalier(j.palier) + '), ' + j.energie.toLocaleString('fr-FR') + ' d\'énergie' + (j.serie >= 2 ? ', ' + j.serie + ' j en forme' : ''));
  return {
    title: (finale ? '🏁 Classement final des planètes · ' : '🪐 Classement des planètes · ') + 'semaine ' + semaine.slice(-2), color: 0x3df5ff,
    description: lignes.length ? lignes.join('\n') : 'Personne n\'a encore montré sa planète cette semaine. Sois le premier avec `/planete` !',
    footer: { text: joueurs.length + ' planète' + (joueurs.length > 1 ? 's' : '') + ' cette semaine · classement par énergie, remis à zéro chaque lundi' },
  };
}
/** Le lundi (déclencheur Cron) : publie le classement final de la semaine écoulée dans #tes-captures, une seule fois. */
async function publierClassement(env) {
  const maintenant = new Date();
  if (maintenant.getUTCDay() !== 1 || maintenant.getUTCHours() < 8) return 'pas lundi matin';
  const passee = semaineIso(new Date(maintenant.getTime() - 3 * 86400000));
  if (await env.LICENCES.get('plan-publie:' + passee)) return 'déjà publié';
  const etat = JSON.parse(await env.LICENCES.get('serveur') || '{}');
  const salon = (etat.salons || {}).captures;
  if (!salon) return 'salon des captures inconnu';
  await env.LICENCES.put('plan-publie:' + passee, '1', { expirationTtl: 30 * 86400 });
  const carte = await carteClassement(env, passee, true);
  if (/^Personne/.test(carte.description)) return 'aucune planète';
  return await appelDiscord(env, 'POST', '/channels/' + salon + '/messages', { embeds: [carte], allowed_mentions: { parse: [] } }) ? 'classement publié' : 'échec';
}

// ------------------------------------------------------------ annonce automatique des nouvelles versions (GitHub)
// Appelée toutes les heures par le déclencheur Cron de Cloudflare (et par le bouton de /admin). Une version n'est annoncée qu'une fois.
const DEPOT = 'damiencoussot-ai/nettoyage-pc';
async function annoncerVersion(env, forcer) {
  const etat = JSON.parse(await env.LICENCES.get('serveur') || '{}');
  const salon = (etat.salons || {}).maj;
  if (!salon) return 'Salon #mises-à-jour inconnu : clique d\'abord sur « Organiser le serveur Discord ».';
  let rel;
  try {
    const r = await fetch('https://api.github.com/repos/' + DEPOT + '/releases/latest', { headers: { 'User-Agent': 'velox-licences', Accept: 'application/vnd.github+json' } });
    if (!r.ok) return 'GitHub ne répond pas (' + r.status + ').';
    rel = await r.json();
  } catch (e) { return 'GitHub injoignable.'; }
  const tag = String(rel.tag_name || '');
  if (!tag) return 'Aucune version publiée.';
  if (!forcer && await env.LICENCES.get('annonce:derniere') === tag) return 'La version ' + tag + ' est déjà annoncée.';
  const version = tag.replace(/^v/i, '');
  // l'installateur doit être celui de CETTE version (sinon, erreur de publication : on n'annonce pas)
  const exe = (rel.assets || []).find((a) => a.name === 'Velox-Setup-' + version + '.exe') || (rel.assets || []).find((a) => a.name === 'NettoyagePC-Setup-' + version + '.exe');
  if (!exe) return 'La version ' + version + ' ne contient pas son installateur (Velox-Setup-' + version + '.exe) : annonce suspendue. Vérifie les fichiers joints sur GitHub.';
  let notes = String(rel.body || '').replace(/\r/g, '').replace(/^SHA256.*$/gim, '').trim();
  if (notes.length > 3500) notes = notes.slice(0, 3500).replace(/\n[^\n]*$/, '') + '\n…';
  const role = (etat.roles || {}).annonces;
  const msg = {
    content: role ? '<@&' + role + '>' : '', allowed_mentions: { parse: [], roles: role ? [role] : [] },
    embeds: [{ title: '🆕 Velox ' + version + ' est disponible !', url: rel.html_url || SITE, color: MAGENTA, description: notes || 'Nouvelle version de Velox.',
      footer: { text: 'Velox se met à jour tout seul, ou télécharge-le ci-dessous.' }, timestamp: rel.published_at || new Date().toISOString() }],
    components: [{ type: 1, components: [{ type: 2, style: 5, label: 'Télécharger Velox ' + version, url: exe ? exe.browser_download_url : SITE }].concat(rel.html_url ? [{ type: 2, style: 5, label: 'Voir sur GitHub', url: rel.html_url }] : []) }],
  };
  const m = await appelDiscord(env, 'POST', '/channels/' + salon + '/messages', msg);
  if (!m) return 'Discord a refusé le message (le bot a-t-il le droit d\'écrire dans #mises-à-jour ?).';
  await env.LICENCES.put('annonce:derniere', tag);
  await rafraichirMessages(env, etat, version);
  return 'Version ' + version + ' annoncée dans #mises-à-jour.';
}

/** Après l'annonce d'une version : les messages du bot déjà publiés montrent aussi ses nouveautés (modifiés, donc sans notification). */
async function rafraichirMessages(env, etat, version) {
  for (const [cle, salon, contenu] of messagesServeur(env, etat, version)) {
    const m = (etat.messages || {})[cle];
    if (m && m.canal === (etat.salons || {})[salon]) await appelDiscord(env, 'PATCH', '/channels/' + m.canal + '/messages/' + m.id, contenu);
  }
}

/** Logo Velox sur Discord : icône du serveur, photo du bot et icône de l'application (bouton de /admin). */
async function changerLogo(env) {
  if (!env.DISCORD_BOT_TOKEN || !env.DISCORD_GUILD_ID) return 'DISCORD_BOT_TOKEN ou DISCORD_GUILD_ID manquant.';
  const etapes = [
    ['Icône du serveur', '/guilds/' + env.DISCORD_GUILD_ID, { icon: LOGO_DISCORD }, 'donne la permission « Administrateur » au rôle du bot, puis reclique'],
    ['Photo du bot', '/users/@me', { avatar: LOGO_DISCORD }, 'Discord limite les changements de photo : reclique dans une heure'],
    ['Icône de l\'application', '/applications/@me', { icon: LOGO_DISCORD }, 'reclique dans quelques minutes'],
  ];
  const lignes = [];
  for (const [nom, chemin, corps, conseil] of etapes) {
    lignes.push(await appelDiscord(env, 'PATCH', chemin, corps) ? nom + ' : changée.' : nom + ' : refusée par Discord (' + conseil + ').');
  }
  return lignes.join('\n');
}

async function installerCommandes(env) {
  if (!env.DISCORD_APP_ID || !env.DISCORD_BOT_TOKEN) return 'DISCORD_APP_ID ou DISCORD_BOT_TOKEN manquant.';
  const commandes = [
    { name: 'premium', description: 'S\'abonner à Velox Premium (' + PRIX_COURT + ', sans engagement) : clé en message privé', type: 1 },
    { name: 'ma-cle', description: 'Revoir ta clé Velox Premium (visible seulement par toi)', type: 1 },
    { name: 'telecharger', description: 'Télécharger Velox (gratuit) : l\'installateur directement, sans passer par le site', type: 1 },
    { name: 'essai', description: 'Essayer Velox Premium gratuitement pendant 7 jours', type: 1 },
    { name: 'score', description: 'Montrer ton rang de joueur Velox (code copié depuis le QG Gamer)', type: 1, options: [{ type: 3, name: 'code', description: 'Ton code VLX1-… (Velox : QG Gamer → Partager sur Discord)', required: true, max_length: 60 }] },
    { name: 'planete', description: 'Montrer ta planète Velox et entrer dans le classement de la semaine', type: 1, options: [{ type: 3, name: 'code', description: 'Ton code VLP1-… (Velox : Planète → Partager ma planète)', required: true, max_length: 40 }] },
    { name: 'classement-planetes', description: 'Voir le classement des planètes Velox de la semaine', type: 1 },
    { name: 'avis', description: 'Donner ton avis sur Velox Premium (membres Premium et testeurs)', type: 1, dm_permission: false,
      options: [{ type: 4, name: 'note', description: 'Ta note', required: true, choices: [5, 4, 3, 2, 1].map((n) => ({ name: ETOILES(n) + ' ' + n + '/5', value: n })) },
        { type: 3, name: 'commentaire', description: 'Ce que tu aimes, ce qui manque (publié tel quel)', required: true, min_length: 20, max_length: 1000 }] },
    { name: 'cle-offerte', description: 'Admin : offrir une clé Velox Premium à un membre', type: 1, default_member_permissions: '8', dm_permission: false,
      options: [{ type: 6, name: 'membre', description: 'Le membre qui reçoit la clé', required: true },
        { type: 4, name: 'duree', description: 'Durée de la clé (elle s\'arrête toute seule)', required: true, choices: DUREES.slice(1).map((j) => ({ name: nomDuree(j), value: j })).concat([{ name: 'À vie', value: 0 }]) },
        { type: 3, name: 'raison', description: 'Testeur, concours, partenariat…', required: false, max_length: 100 }] },
  ];
  const r = await appelDiscord(env, 'PUT', '/applications/' + env.DISCORD_APP_ID + '/commands', commandes);
  return r ? commandes.length + ' commandes installées (/premium, /ma-cle, /telecharger, /essai, /score, /planete, /classement-planetes, /avis, /cle-offerte).' : 'échec : vérifie DISCORD_APP_ID et DISCORD_BOT_TOKEN.';
}

// ------------------------------------------------------------ organisation du serveur Discord (bouton de /admin)
// Range les salons en catégories, crée ce qui manque, met les droits (lecture seule, salon Premium) et publie les
// messages du bot. Rien n'est supprimé. Peut être relancé : ce qui existe déjà est retrouvé (par son nom) et mis à jour.
const VOIR = 0x400n, ECRIRE = 0x800n, FILS = 0x4000000000n | 0x800000000n, CONNECTER = 0x100000n, PARLER = 0x200000n;
const OR = 0xffc83d, VIOLET = 0x7c5cff;
const ROLES_CHOIX = [
  { cle: 'gamer', nom: '🎮 Gamer', couleur: MAGENTA, texte: 'tu joues sur PC : salon gaming, sessions entre joueurs, astuces FPS' },
  { cle: 'travail', nom: '💼 Travail', couleur: 0x4f8cff, texte: 'PC de travail : astuces de vitesse et de sauvegarde' },
  { cle: 'famille', nom: '🏠 Famille', couleur: 0x2ecc71, texte: 'PC de la maison : protection et entretien simple' },
  { cle: 'annonces', nom: '🔔 Annonces', couleur: 0xf1c40f, texte: 'être prévenu à chaque nouvelle version de Velox', mention: true },
];
const PLAN_SERVEUR = [
  { cle: 'cat-bienvenue', nom: '👋 BIENVENUE', salons: [
    { cle: 'regles', nom: '📜・règles', alias: ['regles', 'reglement', 'rules'], lecture: true, sujet: 'Les règles du serveur Velox' },
    { cle: 'bienvenue', nom: '👋・bienvenue', alias: ['bienvenue', 'welcome', 'accueil'], lecture: true, sujet: 'Bienvenue ! Par où commencer' },
    { cle: 'decouvrir', nom: '✨・découvrir-velox', alias: ['decouvrir-velox', 'decouvrir', 'presentation', 'fonctionnalites'], lecture: true, sujet: 'Tout ce que fait Velox, en images : entretien du PC, planète, jeu, Studio son, Premium' },
    { cle: 'annonces', nom: '📢・annonces', alias: ['annonce', 'annonces'], lecture: true, sujet: 'Les nouveautés de Velox' },
    { cle: 'maj', nom: '🆕・mises-à-jour', alias: ['mises-a-jour', 'mise-a-jour', 'maj'], lecture: true, sujet: 'Chaque nouvelle version de Velox' }] },
  { cle: 'cat-velox', nom: '⚡ VELOX', salons: [
    { cle: 'general', nom: '💬・général', alias: ['general', 'discussion'], sujet: 'Discute de tout avec la communauté' },
    { cle: 'gaming', nom: '🎮・gaming', alias: ['gaming', 'jeux'], sujet: 'Tes jeux, tes FPS, et tes réglages de Pas boostés à échanger (code Velox Sync VLX-…)' },
    { cle: 'captures', nom: '📸・tes-captures', alias: ['tes-captures', 'captures'], sujet: 'Montre ton rang (/score), ta planète (/planete), ta carte de joueur, ton setup' },
    { cle: 'avis', nom: '⭐・avis', alias: ['avis', 'reviews'], sujet: 'Les avis vérifiés (/avis) et tes retours sur Velox : ce que tu aimes, ce qui manque' },
    { cle: 'roles', nom: '🎭・rôles', alias: ['roles'], lecture: true, sujet: 'Choisis tes rôles en un clic' }] },
  { cle: 'cat-premium', nom: '💎 PREMIUM', salons: [
    { cle: 'acheter', nom: '💎・acheter-premium', alias: ['acheter-premium', 'premium-boutique', 'boutique'], lecture: true, sujet: 'Velox Premium : ' + PRIX_COURT + ' sans engagement' },
    { cle: 'salon-premium', nom: '👑・salon-premium', alias: ['salon-premium'], premium: true, sujet: 'Réservé aux membres Premium' }] },
  { cle: 'cat-aide', nom: '🛟 AIDE', salons: [
    { cle: 'support', nom: '🛟・support', alias: ['support', 'aide'], sujet: 'Un souci avec Velox ? Explique-le ici (ne donne jamais ta clé)' },
    { cle: 'idees', nom: '💡・idées', alias: ['idees', 'suggestions'], sujet: 'Tes idées pour les prochaines versions' }] },
  { cle: 'cat-vocal', nom: '🔊 VOCAL', salons: [
    { cle: 'v-general', nom: '🔊 Général', type: 2, alias: ['general'] },
    { cle: 'v-gaming', nom: '🎮 Gaming', type: 2, alias: ['gaming'] },
    { cle: 'v-gaming2', nom: '🎮 Gaming 2', type: 2, alias: ['gaming2', 'gaming-2'] },
    { cle: 'v-premium', nom: '💎 Premium', type: 2, alias: ['premium'], premium: true }] },
];
const normal = (s) => String(s || '').toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[^a-z0-9-]/g, '').replace(/^-+|-+$/g, '');

async function organiserServeur(env) {
  const G = env.DISCORD_GUILD_ID;
  if (!G || !env.DISCORD_BOT_TOKEN) return 'DISCORD_GUILD_ID ou DISCORD_BOT_TOKEN manquant.';
  let appels = 0; const journal = [], erreurs = [];
  // adresse de Discord (les essais automatiques la remplacent par un faux Discord local ; seulement en http://127.0.0.1)
  const base = /^http:\/\/127\.0\.0\.1:\d+\/api\/v10$/.test(env.DISCORD_API_ESSAI || '') ? env.DISCORD_API_ESSAI : API_DISCORD;
  // appel à Discord avec un budget (Cloudflare gratuit : 50 appels par clic) et une attente si Discord demande de ralentir
  const api = async (m, chemin, corps) => {
    for (let essai = 0; essai < 2; essai++) {
      if (appels >= 46) throw new Error('budget');
      appels++;
      const r = await fetch(base + chemin, { method: m, headers: { Authorization: 'Bot ' + env.DISCORD_BOT_TOKEN, 'Content-Type': 'application/json', 'X-Audit-Log-Reason': 'Organisation Velox' }, body: corps === undefined ? undefined : JSON.stringify(corps) });
      if (r.status === 429 && essai === 0) { let s = 2; try { s = Math.min(5, Number((await r.json()).retry_after) || 2); } catch (e) { /* 2 s */ } await new Promise((x) => setTimeout(x, s * 1000)); continue; }
      if (!r.ok) { erreurs.push(m + ' ' + chemin.replace(/\d{15,22}/g, '…') + ' → ' + r.status); return null; }
      return r.status === 204 ? {} : await r.json();
    }
    return null;
  };
  const etat = JSON.parse(await env.LICENCES.get('serveur') || '{}');
  etat.roles = etat.roles || {}; etat.salons = etat.salons || {}; etat.messages = etat.messages || {};
  try {
    const salons = await api('GET', '/guilds/' + G + '/channels'), roles = await api('GET', '/guilds/' + G + '/roles');
    if (!salons || !roles) return 'Le bot ne peut pas lire le serveur. Dans Discord : Paramètres du serveur → Rôles → rôle « Velox » → coche « Administrateur », puis reclique.\n' + erreurs.join('\n');
    // 1. rôles à choisir + rôle Premium mis en avant (doré, affiché à part)
    for (const ro of ROLES_CHOIX) {
      let r = roles.find((x) => x.id === etat.roles[ro.cle]) || roles.find((x) => normal(x.name) === normal(ro.nom));
      if (!r) { r = await api('POST', '/guilds/' + G + '/roles', { name: ro.nom, color: ro.couleur, mentionable: !!ro.mention }); if (r) journal.push('rôle créé : ' + ro.nom); }
      if (r) etat.roles[ro.cle] = r.id;
    }
    const prem = roles.find((x) => x.id === env.DISCORD_ROLE_PREMIUM);
    if (prem && (prem.color !== OR || !prem.hoist)) { if (await api('PATCH', '/guilds/' + G + '/roles/' + prem.id, { color: OR, hoist: true })) journal.push('rôle Premium : doré et affiché à part'); }
    // 2. catégories et salons
    const pris = new Set();
    const trouver = (type, cleEtat, alias) => {
      let s = salons.find((x) => x.id === etat.salons[cleEtat] && !pris.has(x.id));
      if (!s) s = salons.find((x) => x.type === type && !pris.has(x.id) && alias.includes(normal(x.name)));
      if (s) pris.add(s.id);
      return s;
    };
    const positions = [];
    for (let ci = 0; ci < PLAN_SERVEUR.length; ci++) {
      const c = PLAN_SERVEUR[ci];
      let cat = trouver(4, c.cle, [normal(c.nom)]);
      if (!cat) { cat = await api('POST', '/guilds/' + G + '/channels', { name: c.nom, type: 4 }); if (cat) { journal.push('catégorie créée : ' + c.nom); salons.push(cat); pris.add(cat.id); } }
      if (!cat) continue;
      etat.salons[c.cle] = cat.id; positions.push({ id: cat.id, position: ci });
      for (let si = 0; si < c.salons.length; si++) {
        const p = c.salons[si], type = p.type || 0;
        // droits : lecture seule pour tout le monde, ou visible seulement avec le rôle Premium
        let droits = null;
        if (p.lecture) droits = [{ id: G, type: 0, deny: String(ECRIRE | FILS), allow: '0' }];
        if (p.premium && env.DISCORD_ROLE_PREMIUM) {
          const base = type === 2 ? VOIR | CONNECTER : VOIR;
          droits = [{ id: G, type: 0, deny: String(base), allow: '0' }, { id: env.DISCORD_ROLE_PREMIUM, type: 0, allow: String(type === 2 ? base | PARLER : base | ECRIRE), deny: '0' }];
        }
        let s = trouver(type, p.cle, p.alias.concat([normal(p.nom)]));
        if (s) {
          const modif = {};
          if (s.name !== p.nom) modif.name = p.nom;
          if (s.parent_id !== cat.id) modif.parent_id = cat.id;
          if (type === 0 && p.sujet && s.topic !== p.sujet) modif.topic = p.sujet;
          if (droits) {
            const gardes = (s.permission_overwrites || []).filter((o) => !droits.some((d) => d.id === o.id));
            const voulu = gardes.concat(droits);
            const pareil = (s.permission_overwrites || []).length === voulu.length && droits.every((d) => (s.permission_overwrites || []).some((o) => o.id === d.id && String(o.allow) === d.allow && String(o.deny) === d.deny));
            if (!pareil) modif.permission_overwrites = voulu;
          }
          if (Object.keys(modif).length) { if (await api('PATCH', '/channels/' + s.id, modif)) journal.push('salon rangé : ' + p.nom); }
        } else {
          const corps = { name: p.nom, type, parent_id: cat.id };
          if (type === 0 && p.sujet) corps.topic = p.sujet;
          if (droits) corps.permission_overwrites = droits;
          s = await api('POST', '/guilds/' + G + '/channels', corps);
          if (s) { journal.push('salon créé : ' + p.nom); salons.push(s); pris.add(s.id); }
        }
        if (s) { etat.salons[p.cle] = s.id; positions.push({ id: s.id, position: si }); }
      }
    }
    // les anciennes catégories (vides) passent en bas ; elles ne sont pas supprimées
    salons.filter((x) => x.type === 4 && !pris.has(x.id)).forEach((x, k) => positions.push({ id: x.id, position: 20 + k }));
    if (positions.length) await api('PATCH', '/guilds/' + G + '/channels', positions);
    // 3. message automatique de Discord à chaque arrivée : dans #bienvenue
    if (etat.salons.bienvenue) await api('PATCH', '/guilds/' + G, { system_channel_id: etat.salons.bienvenue });
    await env.LICENCES.put('serveur', JSON.stringify(etat));
    // 4. messages du bot (modifiés s'ils existent déjà)
    const publiee = await derniereVersion(env);
    for (const [cle, salon, contenu] of messagesServeur(env, etat, publiee ? publiee.version : '')) {
      if (!etat.salons[salon]) continue;
      const ancien = etat.messages[cle];
      let m = null;
      if (ancien && ancien.canal === etat.salons[salon]) m = await api('PATCH', '/channels/' + ancien.canal + '/messages/' + ancien.id, contenu);
      if (!m) { m = await api('POST', '/channels/' + etat.salons[salon] + '/messages', contenu); if (m) journal.push('message publié : ' + cle); }
      if (m && m.id) etat.messages[cle] = { canal: etat.salons[salon], id: m.id };
    }
  } catch (e) {
    await env.LICENCES.put('serveur', JSON.stringify(etat));
    if (e.message === 'budget') return journal.concat(['', 'Pas tout à fait fini (limite d\'appels de Cloudflare) : reclique sur « Organiser le serveur Discord » pour terminer.']).concat(erreurs).join('\n');
    return 'Erreur : ' + e.message;
  }
  await env.LICENCES.put('serveur', JSON.stringify(etat));
  return (journal.length ? journal.join('\n') : 'Tout était déjà en place (messages mis à jour).') + '\n\nTerminé.' +
    (erreurs.length ? '\nProblèmes (donne la permission « Administrateur » au rôle du bot si besoin) :\n' + erreurs.join('\n') : '') +
    '\nLes anciennes catégories vides (« Salons textuels », « Salons vocaux ») sont descendues en bas : tu peux les supprimer toi-même.';
}

/** Vrai si « version » (5.36, 5.9.7…) est au moins « mini », nombre par nombre : 5.9 est avant 5.36. */
function auMoins(version, mini) {
  const a = String(version || '').split('.').map(Number), b = mini.split('.').map(Number);
  for (let k = 0; k < b.length; k++) { const x = a[k] || 0; if (x !== b[k]) return x > b[k]; }
  return true;
}
/** « version » = dernière version publiée : les nouveautés de la 5.36 n'apparaissent pas avant sa sortie. */
function messagesServeur(env, etat, version) {
  const v536 = auMoins(version, '5.36');
  const G = env.DISCORD_GUILD_ID, s = etat.salons, lien = (c) => 'https://discord.com/channels/' + G + '/' + c;
  const m = (c) => (s[c] ? '<#' + s[c] + '>' : '#' + c);
  const sansMention = { parse: [] };
  return [
    ['regles', 'regles', { allowed_mentions: sansMention, embeds: [{
      title: '📜 Règles du serveur Velox', color: MAGENTA,
      description: '**1. Respect.** Pas d\'insultes, de harcèlement ni de propos haineux.\n' +
        '**2. Pas de spam ni de pub** pour d\'autres serveurs ou produits sans accord.\n' +
        '**3. Rien de choquant ou d\'illégal** (cracks, liens douteux, contenu NSFW).\n' +
        '**4. Ta clé Premium est secrète.** Ne la poste jamais : le staff ne te la demandera **jamais**.\n' +
        '**5. Un souci avec Velox ?** Va dans ' + m('support') + ', avec une capture si possible.\n' +
        '**6. Pseudo et avatar corrects.**\n\nLe staff peut retirer un message ou un membre qui ne respecte pas ces règles.',
      footer: { text: 'En restant sur le serveur, tu acceptes ces règles.' } }] }],
    ['bienvenue', 'bienvenue', { allowed_mentions: sansMention, embeds: [{
      title: '👋 Bienvenue sur le serveur officiel de Velox !', color: VIOLET,
      description: '**Velox** nettoie, accélère et protège ton PC Windows : gratuit, sans pub, et rien n\'est supprimé sans ton accord.\n\n' +
        '**Par où commencer ?**\n✨ Découvre tout ce que fait Velox dans ' + m('decouvrir') + '\n📜 Lis les ' + m('regles') + '\n🎭 Choisis tes rôles dans ' + m('roles') + '\n💬 Présente-toi dans ' + m('general') + '\n⭐ Donne ton avis avec `/avis` dans ' + m('avis') + '\n🏆 Montre ton rang (`/score`) et ta planète (`/planete`) dans ' + m('captures') + '\n🎧 Échange tes réglages de son dans ' + m('gaming') + '\n💎 Débloque tout avec Premium dans ' + m('acheter') + '\n🛟 Une question ? ' + m('support'),
      footer: { text: 'Velox · Windows 10 et 11' } }],
      components: [{ type: 1, components: [
        { type: 2, style: 1, label: 'Télécharger Velox', emoji: { name: '⬇️' }, custom_id: 'telecharger' },
        { type: 2, style: 1, label: 'Velox Premium', emoji: { name: '💎' }, custom_id: 'premium' },
      ].concat(s.roles ? [{ type: 2, style: 5, label: 'Choisir mes rôles', emoji: { name: '🎭' }, url: lien(s.roles) }] : []) }] }],
    // vitrine : Velox, la planète, le Studio son, les joueurs, Premium (images du site officiel).
    // Seulement ce qui est dans la dernière version publiée ; Discord limite un message à 6000 caractères en tout.
    ['decouvrir', 'decouvrir', { allowed_mentions: sansMention, embeds: [
      { title: '⚡ Velox : ton PC Windows rapide, propre et protégé', color: VIOLET, url: SITE,
        description: '**Gratuit, sans pub, sans pistage.** Windows 10 et 11.\n\n' +
          '🧹 **Nettoyer** : fichiers inutiles, gros fichiers, doublons (les shaders de tes jeux sont gardés)\n🚀 **Accélérer** : démarrage, réglages des jeux, plein potentiel du matériel\n' +
          '🛡️ **Protéger** : bouclier anti-arnaque, sécurité, mises à jour, pilotes\n💾 **Outils** : sauvegarde, réseau, aide à distance, mode simple pour tes proches\n\n' +
          '**Rien n\'est supprimé sans ton accord**, chaque action est expliquée, et tout s\'annule depuis l\'Historique.',
        image: { url: SITE + 'img/accueil.png' } },
      { title: '🪐 Ta planète en fond d\'écran', color: 0x4f8cff,
        description: 'Ton PC devient une petite planète, derrière tes icônes. **Gratuit.**\n\n' +
          '🌱 Elle grandit quand ton PC va bien : 20 paliers, puis des paliers de légende\n🎯 Trois missions par jour, et un album de créatures à compléter\n' +
          '🏆 Montre-la avec `/planete` et entre dans le classement de la semaine (`/classement-planetes`)\n🍃 Elle ralentit ou s\'arrête quand un jeu ou une fenêtre la cache' },
      { title: '🎧 Studio son : entends chaque pas', color: MAGENTA,
        description: 'Fait pour les jeux de tir (**Call of Duty / Warzone**, Valorant, CS2, Apex…). Inclus dans Premium.\n\n' +
          '👣 **Pas boostés** : les pas remontent, les explosions et les tirs sont tenus. Quatre forces, deux styles (Puissant ou Net)\n' +
          '🤫 **Ton arme** et **Mes pas plus discrets** : tes propres sons prennent moins de place\n🌊 **L\'Onde** : le son du jeu en relief animé, en direct\n' +
          (v536 ? '🎮 **Velox Studio** : la sortie audio à choisir dans ton jeu, en stéréo ou en 7.1\n💀 **Réécouter ma mort** : appuie sur F10 après une mort, puis réécoute les 30 dernières secondes après ta partie\n' : '') +
          '🔁 **Réécouter sans / avec** : tes 10 dernières secondes de partie, au même volume\n🔗 **Velox Sync** : partage ton réglage avec un code à coller ici\n' +
          '🎥 **Mode streamer** : tu entends les pas remontés, tes viewers entendent le son normal\n⌨️ **En pleine partie** : Ctrl+Alt+F6 (marche / arrêt), F7 / F8 (moins / plus fort)\n\n' +
          '**Le jeu n\'est jamais touché** : Velox règle seulement le son de Windows, et tout s\'annule. Il faut VB-Cable (gratuit), Velox t\'aide à l\'installer.',
        image: { url: SITE + 'img/studio-simple.webp' } },
      { title: '🎮 Pour les joueurs', color: OR,
        description: '🩺 **Diagnostic sur 100** : Velox note ton PC pour jouer, avec un bouton pour chaque correction\n' +
          (v536 ? '▶️ **Bouton JOUER** : il active le mode jeu, puis lance ton jeu\n' : '') + '🏆 **QG Gamer** : ton rang, tes succès, tes défis du jour, et ta carte à montrer ici avec `/score`\n' +
          '⚡ **BOOST** : le mode jeu explique ce qu\'il fait, ligne par ligne\n📊 **Overlay en jeu** : place-le où tu veux (Ctrl+Alt+M), avec ton ping\n' +
          '🌐 **Test réseau pour les jeux** : ton ping quand la connexion est chargée, noté de A+ à F\n' +
          '💎 **Mode jeu automatique** et **Preuve en FPS** : tes images par seconde mesurées avant / après',
        image: { url: SITE + 'img/gamer.webp' } },
      { title: '💎 Velox Premium · ' + PRIX_COURT, color: OR,
        description: 'Tous les outils de pro, débloqués d\'un coup :\n' +
          '🎧 Studio son et Pas boostés · 🎮 Mode jeu automatique · 📈 Preuve en FPS · 🛡️ Gardien en temps réel · 🔍 « Pourquoi mon PC ralentit ? » · 🩺 Santé prédictive\n' +
          '💾 Sauvegarde automatique · 💥 Analyse des plantages et du démarrage · 🤖 Assistant local\n\n' +
          '🎁 **Essai gratuit 7 jours** dans Velox, sans carte bancaire, une fois par PC.\nSans engagement · satisfait ou remboursé 14 jours · ' + LIMITE_PC + ' PC.',
        footer: { text: 'Velox · Windows 10 et 11' } }],
      components: [{ type: 1, components: [
        { type: 2, style: 1, label: 'Télécharger Velox', emoji: { name: '⬇️' }, custom_id: 'telecharger' },
        { type: 2, style: 2, label: 'Essai gratuit 7 jours', emoji: { name: '🎁' }, custom_id: 'essai' },
        { type: 2, style: 3, label: 'S\'abonner', emoji: { name: '💎' }, custom_id: 'premium' }] }] }],
    ['roles', 'roles', { allowed_mentions: sansMention, embeds: [{
      title: '🎭 Choisis tes rôles', color: MAGENTA,
      description: 'Clique sur un bouton pour **ajouter** le rôle, reclique pour **l\'enlever**.\n\n' + ROLES_CHOIX.map((r) => '**' + r.nom + '** : ' + r.texte).join('\n') +
        '\n\n**💎 Premium** est donné automatiquement quand tu t\'abonnes.' }],
      components: [{ type: 1, components: ROLES_CHOIX.map((r) => ({ type: 2, style: 2, label: r.nom.replace(/^\S+\s/, ''), emoji: { name: r.nom.split(' ')[0] }, custom_id: 'role:' + r.cle })) }] }],
    ['acheter', 'acheter', { allowed_mentions: sansMention, embeds: [{
      title: '💎 Velox Premium · ' + PRIX_COURT, color: OR,
      description: '**Tous les outils de pro débloqués d\'un coup :**\n' +
        '🎧 Studio son : Pas boostés, L\'Onde, Velox Sync et mode streamer\n' + (v536 ? '💀 Réécouter ma mort, et Velox Studio en 7.1\n👤 Ton espace membre dans Velox : licence, réglages de son par jeu, outils\n' : '') + '🎮 Mode jeu automatique dès que tu lances un jeu\n🛡️ Gardien en temps réel (alerte quand un programme abuse)\n📈 Preuve en FPS avant / après\n' +
        '💾 Sauvegarde automatique de tes dossiers\n🔄 Mise à jour automatique de tes applications\n…et bien plus.\n\n' +
        '**Comment ça marche ?**\n1. Clique sur **S\'abonner** (ou tape `/premium`)\n2. Paie en toute sécurité avec **Stripe**\n3. Ta clé arrive **en message privé** + le rôle 💎 Premium\n4. Dans Velox : onglet **Premium** → **J\'ai une clé**',
      footer: { text: 'Sans engagement · rétractation 14 jours · clé valable sur ' + LIMITE_PC + ' PC' } }],
      components: [{ type: 1, components: [
        { type: 2, style: 3, label: 'S\'abonner', emoji: { name: '💎' }, custom_id: 'premium' },
        { type: 2, style: 1, label: 'Essai gratuit 7 jours', emoji: { name: '🎁' }, custom_id: 'essai' },
        { type: 2, style: 2, label: 'Ma clé', emoji: { name: '🔑' }, custom_id: 'ma-cle' },
        { type: 2, style: 5, label: 'Voir le site', url: SITE }] }] }],
    ['salon-premium', 'salon-premium', { allowed_mentions: sansMention, embeds: [{
      title: '👑 Bienvenue dans le salon Premium', color: OR,
      description: 'Merci de soutenir Velox ! Ici : **aide prioritaire**, **avant-premières** des prochaines versions et un vocal réservé.\n\nTa clé à tout moment : `/ma-cle` (visible seulement par toi).' }] }],
  ];
}

async function basculerRole(env, i, id, cle) {
  if (!env.DISCORD_GUILD_ID || i.guild_id !== env.DISCORD_GUILD_ID) return reponse('Ce bouton marche seulement sur le serveur officiel de Velox.');
  const etat = JSON.parse(await env.LICENCES.get('serveur') || '{}');
  const role = (etat.roles || {})[cle], info = ROLES_CHOIX.find((r) => r.cle === cle);
  if (!role || !info) return reponse('Ce rôle n\'existe plus : préviens le staff.');
  const a = ((i.member || {}).roles || []).includes(role);
  const ok = await appelDiscord(env, a ? 'DELETE' : 'PUT', '/guilds/' + env.DISCORD_GUILD_ID + '/members/' + id + '/roles/' + role);
  if (!ok) return reponse('Impossible de changer ton rôle pour le moment. Réessaie dans un instant.');
  return reponse(a ? 'Rôle **' + info.nom + '** retiré.' : 'Rôle **' + info.nom + '** ajouté !');
}

// ------------------------------------------------------------ logo Velox pour Discord (JPEG 512 × 512, sans bord : Discord arrondit lui-même)
const LOGO_DISCORD = 'data:image/jpeg;base64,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';
