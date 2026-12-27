// Fabrique toutes les images du logo Velox à partir d'un seul dessin vectoriel.
// Usage : node logo/fabriquer-logo.js   (il faut Playwright et Chromium)
// Deux dessins : le logo complet, et un V plus large sans traits de vitesse pour les tailles de 32 pixels et moins.
const fs = require('fs'), path = require('path');
const { chromium } = require('playwright');
const RACINE = path.join(__dirname, '..');

const n = v => +v.toFixed(2);

// Contour fermé dont chaque angle [x, y, rayon] est arrondi par un arc tangent aux deux côtés.
function contourArrondi(points) {
  let d = '';
  points.forEach(([x, y, r], i) => {
    const [ax, ay] = points[(i + points.length - 1) % points.length], [bx, by] = points[(i + 1) % points.length];
    const la = Math.hypot(ax - x, ay - y), lb = Math.hypot(bx - x, by - y);
    const ua = [(ax - x) / la, (ay - y) / la], ub = [(bx - x) / lb, (by - y) / lb];
    const recul = r / Math.tan(Math.acos(ua[0] * ub[0] + ua[1] * ub[1]) / 2);
    const sens = ua[0] * ub[1] - ua[1] * ub[0] < 0 ? 1 : 0;
    d += `${i ? 'L' : 'M'}${n(x + ua[0] * recul)} ${n(y + ua[1] * recul)}A${r} ${r} 0 0 ${sens} ${n(x + ub[0] * recul)} ${n(y + ub[1] * recul)}`;
  });
  return d + 'Z';
}

// Carré aux coins à courbure progressive : l'arrondi commence en douceur, sans cassure avec le côté droit.
function tuile(marge, rayon) {
  const a = marge, b = 512 - marge, l = rayon * 1.35, p = rayon * 0.42;
  return `M${a + l} ${a}H${b - l}C${b - p} ${a} ${b} ${a + p} ${b} ${a + l}V${b - l}C${b} ${b - p} ${b - p} ${b} ${b - l} ${b}H${a + l}C${a + p} ${b} ${a} ${b - p} ${a} ${b - l}V${a + l}C${a} ${a + p} ${a + p} ${a} ${a + l} ${a}Z`;
}

// Avec « petit », la taille en pixels sert à poser le bord et le haut et le bas du V pile sur des pixels entiers.
function dessin(petit) {
  const px = petit ? 512 / petit : 1, cale = v => Math.round(v / px) * px;
  const bord = petit ? px : 9, marge = (petit ? 0 : 12) + bord / 2;
  const haut = cale(94), bas = cale(446);
  const v = petit
    ? contourArrondi([[58, haut, 14], [170, haut, 14], [256, 338, 8], [342, haut, 14], [454, haut, 14], [318, bas, 24], [194, bas, 24]])
    : contourArrondi([[138, 122, 15], [222, 122, 15], [291, 314, 12], [364, 122, 15], [448, 122, 15], [334, 398, 26], [248, 398, 26]]);
  // les traits passent derrière le V : chacun naît transparent et arrive plein sur la lettre
  const trait = (x1, x2, y, h) => `<linearGradient id="t${y}" gradientUnits="userSpaceOnUse" x1="${x1}" y1="0" x2="${x2 - 30}" y2="0"><stop offset="0" stop-color="#22e0ff" stop-opacity="0"/><stop offset=".45" stop-color="#22e0ff" stop-opacity=".35"/><stop offset="1" stop-color="#22e0ff" stop-opacity=".95"/></linearGradient><rect x="${x1}" y="${y - h / 2}" width="${x2 - x1}" height="${h}" rx="${h / 2}" fill="url(#t${y})"/>`;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512">
<defs>
<linearGradient id="fond" x1="0" y1="0" x2=".35" y2="1"><stop offset="0" stop-color="#23263c"/><stop offset=".5" stop-color="#0d1022"/><stop offset="1" stop-color="#05060f"/></linearGradient>
<linearGradient id="bord" x1="0" y1="0" x2="1" y2="1"><stop offset=".08" stop-color="#22c3e6"/><stop offset=".5" stop-color="#7a6fd0"/><stop offset=".92" stop-color="#d022a6"/></linearGradient>
<linearGradient id="v" gradientUnits="userSpaceOnUse" x1="${petit ? 90 : 150}" y1="110" x2="${petit ? 360 : 380}" y2="400"><stop offset="0" stop-color="#25dcff"/><stop offset=".28" stop-color="#4aa3ff"/><stop offset=".58" stop-color="#7f5cff"/><stop offset="1" stop-color="#d63ce6"/></linearGradient>
<filter id="halo" x="-30%" y="-30%" width="160%" height="160%" color-interpolation-filters="sRGB"><feGaussianBlur stdDeviation="16"/></filter>
</defs>
<path d="${tuile(marge, petit ? 100 : 118)}" fill="url(#fond)" stroke="url(#bord)" stroke-width="${bord}"/>
${petit ? '' : `<path d="${v}" fill="url(#v)" opacity=".5" filter="url(#halo)"/>
${trait(56, 215, 201, 16)}${trait(84, 235, 255, 14)}${trait(112, 255, 309, 12)}
`}<path d="${v}" fill="url(#v)"/>
</svg>
`;
}

// Fichier .ico dont chaque taille est une image PNG (lu par Windows depuis Vista).
function ico(images) {
  const tete = Buffer.alloc(6 + 16 * images.length);
  tete.writeUInt16LE(1, 2); tete.writeUInt16LE(images.length, 4);
  let place = tete.length;
  images.forEach(({ taille, png }, i) => {
    const o = 6 + 16 * i;
    tete[o] = tete[o + 1] = taille % 256;
    tete.writeUInt16LE(1, o + 4); tete.writeUInt16LE(32, o + 6);
    tete.writeUInt32LE(png.length, o + 8); tete.writeUInt32LE(place, o + 12);
    place += png.length;
  });
  return Buffer.concat([tete, ...images.map(i => i.png)]);
}

(async () => {
  const complet = dessin(0);
  fs.writeFileSync(path.join(__dirname, 'logo-velox.svg'), complet);
  const nav = await chromium.launch();
  const page = await nav.newPage();
  const rendre = async taille => {
    await page.setViewportSize({ width: taille, height: taille });
    await page.setContent(`<style>*{margin:0}svg{display:block;width:${taille}px;height:${taille}px}</style>${taille <= 32 ? dessin(taille) : complet}`);
    return page.screenshot({ omitBackground: true });
  };
  const ecrire = (nom, octets) => { fs.mkdirSync(path.dirname(path.join(RACINE, nom)), { recursive: true }); fs.writeFileSync(path.join(RACINE, nom), octets); console.log(nom, octets.length); };
  ecrire('docs/img/logo-velox-512.png', await rendre(512));
  ecrire('nouvelle-interface/Assets/logo.png', await rendre(128));
  for (const dossier of ['docs', 'site']) for (const t of [64, 180]) ecrire(`${dossier}/img/icone-${t}.png`, await rendre(t));
  const images = [];
  for (const taille of [16, 20, 24, 32, 40, 48, 64, 128, 256]) images.push({ taille, png: await rendre(taille) });
  for (const nom of ['Velox.ico', 'nouvelle-interface/Assets/Velox.ico']) ecrire(nom, ico(images));
  await nav.close();
})();
