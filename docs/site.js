// Shared by index.html (Turkish) and en/index.html; the page language picks the texts.
'use strict';
const EN = document.documentElement.lang === 'en';
const L = (tr, en) => EN ? en : tr;
const LOCALE = L('tr-TR', 'en-US');
// ---------- colours: same values as src/Boyut.App/Services/Ui.cs ----------
const PALETTE = ['#8AB8EE', '#F3B37C', '#8FD0AE', '#C6A9EC', '#F0A5B7', '#E3CA74', '#A5BCCD', '#9DD3E0', '#D9B8A0', '#B9D58A'];
const CAT = {
  video: [L('Video', 'Video'), '#F0A35E'], audio: [L('Ses', 'Audio'), '#7FC8C0'], image: [L('Görsel', 'Image'), '#E58BA2'], doc: [L('Belge', 'Document'), '#62BC8E'],
  archive: [L('Arşiv', 'Archive'), '#B48DE6'], disk: [L('Disk imajı', 'Disk image'), '#9A86D8'], code: [L('Kod', 'Code'), '#6FA8DC'], exe: [L('Uygulama', 'App'), '#5B9BE6'],
  game: [L('Oyun ve 3D', 'Game and 3D'), '#D4A373'], sys: [L('Sistem ve log', 'System and logs'), '#8FA6BA'], other: [L('Diğer', 'Other'), '#C9CED3'],
};

// ---------- formatting ----------
const nf1 = new Intl.NumberFormat(LOCALE, { maximumFractionDigits: 1 });
const nf0 = new Intl.NumberFormat(LOCALE);
const pct = x => L(`%${nf1.format(x)}`, `${nf1.format(x)}%`);
const UNITS = [L('bayt', 'bytes'), 'KB', 'MB', 'GB', 'TB'];
function fmtSize(b) {
  let i = 0;
  while (b >= 1024 && i < UNITS.length - 1) { b /= 1024; i++; }
  return (i ? nf1.format(b) : nf0.format(b)) + ' ' + UNITS[i];
}
const KB = 1024, MB = KB * 1024, GB = MB * 1024;
const esc = s => s.replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);

// ---------- sample drive (seeded, so every visitor sees the same disk) ----------
let seed = 20251022;
function rnd() { seed = seed + 0x6D2B79F5 | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }
const pick = a => a[Math.floor(rnd() * a.length)];
const pad = (n, w) => String(n).padStart(w, '0');

const KINDS = {
  video: { cat: 'video', name: () => `VID_2025${pad(1 + rnd() * 12 | 0, 2)}${pad(1 + rnd() * 28 | 0, 2)}_${pad(rnd() * 1e6 | 0, 6)}.${pick(['mp4', 'mp4', 'mkv', 'mov'])}` },
  movie: { cat: 'video', name: () => `${pick(L(['Belgesel', 'Konser', 'Ders', 'Sunum', 'Tatil', 'Düğün', 'Doğum günü'], ['Documentary', 'Concert', 'Lecture', 'Talk', 'Holiday', 'Wedding', 'Birthday']))} ${2018 + (rnd() * 8 | 0)}${pick(['', ' (1)', L(' - kısım 2', ' - part 2'), ' 4K'])}.${pick(['mkv', 'mp4'])}` },
  photo: { cat: 'image', name: () => `${pick(['IMG_', 'IMG_', 'DSC0', 'PXL_2025'])}${pad(rnd() * 9999 | 0, 4)}.${pick(['jpg', 'jpg', 'heic', 'cr3', 'png'])}` },
  music: { cat: 'audio', name: () => `${pad(1 + rnd() * 14 | 0, 2)} - ${pick(L(['Giriş', 'Akşam', 'Yol', 'Deniz', 'Rüzgar', 'Son'], ['Intro', 'Evening', 'Road', 'Sea', 'Wind', 'Outro']))}.${pick(['flac', 'mp3', 'mp3'])}` },
  docs: { cat: 'doc', name: () => `${pick(L(['Rapor', 'Fatura', 'Sözleşme', 'Tez', 'Sunum', 'Bütçe', 'Notlar'], ['Report', 'Invoice', 'Contract', 'Thesis', 'Slides', 'Budget', 'Notes']))}_${2021 + (rnd() * 5 | 0)}.${pick(['pdf', 'pdf', 'docx', 'xlsx', 'pptx'])}` },
  dl: { cat: 'archive', name: () => `${pick(L(['kurulum', 'yedek', 'proje', 'fotolar', 'surucu', 'arsiv'], ['setup', 'backup', 'project', 'photos', 'driver', 'archive']))}_${pad(rnd() * 999 | 0, 3)}.${pick(['zip', 'zip', '7z', 'rar'])}` },
  iso: { cat: 'disk', name: () => `${pick([L('Win11_24H2_Turkish_x64', 'Win11_24H2_English_x64'), 'ubuntu-24.04-desktop-amd64', 'Fedora-Workstation-41', 'debian-12-amd64'])}.${pick(['iso', 'iso', 'vhdx'])}` },
  setup: { cat: 'exe', name: () => `${pick(['Setup', 'Installer', L('Kurulum', 'Install'), 'Update'])}_${pad(rnd() * 999 | 0, 3)}.${pick(['exe', 'msi'])}` },
  dll: { cat: 'exe', name: () => `${pick(['core', 'render', 'net', 'media', 'ui', 'crypt', 'gfx', 'audio'])}${pick(['', '32', '64', 'svc'])}_${pad(rnd() * 99 | 0, 2)}.${pick(['dll', 'dll', 'exe', 'sys'])}` },
  code: { cat: 'code', name: () => `${pick(['index', 'main', 'bundle', 'vendor', 'chunk', 'app', 'types'])}.${pad(rnd() * 999 | 0, 3)}.${pick(['js', 'ts', 'map', 'json', 'node', 'wasm'])}` },
  game: { cat: 'game', name: () => `${pick(['pakchunk', 'data', 'textures', 'audio', 'world', 'shaders'])}${pad(rnd() * 99 | 0, 2)}.${pick(['pak', 'pak', 'bin', 'archive', 'vpk'])}` },
  sys: { cat: 'sys', name: () => `${pick(['cache', 'store', 'trace', 'index', 'catalog', 'update'])}_${pad(rnd() * 9999 | 0, 4)}.${pick(['dat', 'log', 'etl', 'cab', 'db', 'tmp'])}` },
  font: { cat: 'other', name: () => `${pick(['segoe', 'arial', 'times', 'consola', 'calibri', 'cambria'])}${pick(['', 'b', 'i', 'z'])}.${pick(['ttf', 'ttc', 'otf'])}` },
};

// leaf folder with `count` files of `kind`; power-law sizes that add up to `gb`
function G(name, gb, kind, count) {
  const w = Array.from({ length: count }, () => Math.pow(rnd() + .02, -1.6));
  const sum = w.reduce((a, b) => a + b, 0);
  const k = KINDS[kind];
  return { name, children: w.map(x => ({ name: k.name(), size: Math.round(gb * GB * x / sum), cat: k.cat })) };
}
const F = (name, gb, cat) => ({ name, size: Math.round(gb * GB), cat });
const D = (name, ...children) => ({ name, children });

const DRIVE = D('C:',
  D('Users',
    D('Deniz',
      D('Videos', G(L('Telefon', 'Phone'), 21, 'video', 70), G(L('Kurgu', 'Edits'), 14.5, 'movie', 18), G(L('Ekran kayıtları', 'Screen recordings'), 6.2, 'video', 30)),
      D('Pictures', G(L('Kamera', 'Camera'), 11.8, 'photo', 140), G(L('2024 Kapadokya', '2024 Cappadocia'), 4.4, 'photo', 90), G(L('Ekran görüntüleri', 'Screenshots'), .9, 'photo', 80)),
      D('Downloads', G(L('İmajlar', 'Images'), 17.6, 'iso', 4), G(L('Arşivler', 'Archives'), 8.3, 'dl', 26), G(L('Kurulumlar', 'Installers'), 3.9, 'setup', 22), G(L('Belgeler', 'Papers'), .7, 'docs', 40)),
      D('Documents', G(L('İş', 'Work'), 2.6, 'docs', 60), G(L('Okul', 'School'), 1.1, 'docs', 40), G(L('Müzik', 'Music'), 5.4, 'music', 70)),
      D(L('Projeler', 'Projects'),
        D('web-site', G('node_modules', 1.9, 'code', 120), G('.next', .6, 'code', 30), G('src', .05, 'code', 30)),
        D(L('mobil-uygulama', 'mobile-app'), G('node_modules', 2.4, 'code', 120), G('build', 1.7, 'code', 30), G('android', .9, 'code', 40)),
        D(L('oyun-motoru', 'game-engine'), G('Library', 3.8, 'game', 60), G('Assets', 2.2, 'game', 40), G('.git', 1.1, 'sys', 20))),
      D('AppData',
        D('Local', G('Temp', 6.3, 'sys', 60), G('npm-cache', 3.1, 'code', 50), G('Google', 2.7, 'sys', 30), G('Packages', 4.8, 'sys', 40), G('Docker', 9.6, 'iso', 3)),
        D('Roaming', G('Discord', 1.2, 'sys', 20), G('Code', .9, 'code', 40), G('Spotify', 3.4, 'music', 30))),
      F('NTUSER.DAT', .02, 'sys')),
    D('Public', G('Documents', .3, 'docs', 10))),
  D('Program Files (x86)',
    D('Steam',
      D('steamapps',
        D('common', G("Baldur's Gate 3", 96, 'game', 40), G('Cyberpunk 2077', 64, 'game', 36), G('Counter-Strike 2', 29, 'game', 30), G('Hades II', 9.2, 'game', 14)),
        G('shadercache', 4.1, 'sys', 20), G('downloading', 2.2, 'game', 6))),
    G('Microsoft', 2.3, 'dll', 40), G('Common Files', 1.4, 'dll', 30)),
  D('Program Files',
    G('Adobe', 13.4, 'dll', 60), G('Microsoft Office', 4.2, 'dll', 50), G('JetBrains', 5.1, 'dll', 40),
    G('NVIDIA Corporation', 2.3, 'dll', 30), G('Docker', 3.2, 'dll', 20), G('dotnet', 1.2, 'dll', 40), G('WindowsApps', 7.8, 'dll', 60)),
  D('Windows',
    G('WinSxS', 9.6, 'dll', 80), G('System32', 6.1, 'dll', 90), G('Installer', 4.2, 'setup', 30),
    G('SoftwareDistribution', 2.4, 'sys', 30), G('SysWOW64', 1.6, 'dll', 60), G('Fonts', .6, 'font', 40), G('Logs', .4, 'sys', 30)),
  F('pagefile.sys', 16, 'sys'),
  F('hiberfil.sys', 12.7, 'sys'),
  D('ProgramData', G('Microsoft', 3.1, 'sys', 30), G('NVIDIA', 1.4, 'sys', 20), G('Package Cache', 2.3, 'setup', 30)),
  D('$Recycle.Bin', G('S-1-5-21', 4.6, 'dl', 18)),
);

// folder sizes, parents and file counts; children sorted largest first like the app
(function finish(n, parent) {
  n.parent = parent;
  if (!n.children) { n.files = 1; return n.size; }
  n.size = 0; n.files = 0;
  for (const c of n.children) { n.size += finish(c, n); n.files += c.files; }
  n.children.sort((a, b) => b.size - a.size);
  return n.size;
})(DRIVE, null);

const pathOf = n => { const p = []; for (let x = n; x; x = x.parent) p.unshift(x.name); return p.join('\\'); };
const colorOf = (n, i) => n.children ? PALETTE[i % PALETTE.length] : CAT[n.cat][1];

// ---------- squarified treemap: port of src/Boyut.Core/Layout/Squarifier.cs ----------
function squarify(values, x, y, width, height) {
  const out = values.map(() => null);
  let total = 0;
  for (const v of values) if (v > 0) total += v;
  if (!values.length || width <= 0 || height <= 0 || total <= 0) return out;
  const scale = width * height / total;
  const area = values.map(v => v > 0 ? v * scale : 0);
  const order = values.map((_, i) => i).filter(i => values[i] > 0).sort((a, b) => area[b] - area[a]);
  const worst = (s, e, sum, side) => {
    let max = 0, min = Infinity;
    for (let k = s; k < e; k++) { const a = area[order[k]]; if (a > max) max = a; if (a < min) min = a; }
    const s2 = side * side, sum2 = sum * sum;
    return Math.max(s2 * max / sum2, sum2 / (s2 * min));
  };
  let cx = x, cy = y, cw = width, ch = height, start = 0;
  while (start < order.length) {
    const side = Math.min(cw, ch);
    let end = start, rowSum = 0, w = Infinity;
    while (end < order.length) {
      const cand = rowSum + area[order[end]];
      const candWorst = worst(start, end + 1, cand, side);
      if (end > start && candWorst > w) break;
      rowSum = cand; w = candWorst; end++;
    }
    if (cw >= ch) {
      const rw = rowSum / ch; let py = cy;
      for (let k = start; k < end; k++) { const h = area[order[k]] / rw; out[order[k]] = [cx, py, rw, h]; py += h; }
      cx += rw; cw -= rw;
    } else {
      const rh = rowSum / cw; let px = cx;
      for (let k = start; k < end; k++) { const ww = area[order[k]] / rh; out[order[k]] = [px, cy, ww, rh]; px += ww; }
      cy += rh; ch -= rh;
    }
    start = end;
  }
  return out;
}

// ---------- treemap view ----------
const mapEl = document.getElementById('map');
const crumbsEl = document.getElementById('crumbs');
const statEl = document.getElementById('scanstat');
const tip = document.getElementById('tip');
let current = DRIVE;
let scanning = !matchMedia('(prefers-reduced-motion: reduce)').matches;
const GAP = 3, HEAD = 22;

// lighter variants of the parent colour, so nested folders read as part of their parent
function shade(color, j) {
  const f = [.14, .26, .06, .34, .2, .1, .3][j % 7];
  const n = parseInt(color.slice(1), 16);
  const rgb = color[0] === '#' ? [n >> 16, n >> 8 & 255, n & 255] : color.match(/\d+/g).map(Number);
  const [r, g, b] = rgb.map(c => Math.round(c + (255 - c) * f));
  return `rgb(${r},${g},${b})`;
}

// deeper levels drawn inside a folder tile, until the boxes get too small to read
function nest(parentEl, n, x, y, w, h, color, depth) {
  if (w < 6 || h < 6 || depth > 7) return;
  const rects = squarify(n.children.map(c => c.size), x, y, w, h);
  n.children.forEach((c, j) => {
    const q = rects[j];
    if (!q || q[2] < 3 || q[3] < 3) return;
    const d = document.createElement('div');
    const cw = q[2] - 2, chh = q[3] - 2;
    const fill = c.children ? shade(color, j + depth) : CAT[c.cat][1];
    d.className = 'in';
    d.style.cssText = `left:${q[0] + 1}px;top:${q[1] + 1}px;width:${cw}px;height:${chh}px;background:${fill}`;
    d.node = c;
    parentEl.appendChild(d);
    if (!c.children) return;
    const labelled = cw > 70 && chh > 40;
    if (labelled) {
      const l = document.createElement('div');
      l.className = 'ilbl';
      l.textContent = c.name;
      d.appendChild(l);
    }
    nest(d, c, 2, labelled ? 16 : 2, cw - 4, chh - (labelled ? 18 : 4), fill, depth + 1);
  });
}

function render() {
  const W = mapEl.clientWidth, H = mapEl.clientHeight;
  const kids = current.children;
  const rects = squarify(kids.map(k => k.size), 0, 0, W, H);
  const frag = document.createDocumentFragment();
  kids.forEach((n, i) => {
    const r = rects[i];
    if (!r) return;
    const x = r[0] + GAP / 2, y = r[1] + GAP / 2, w = r[2] - GAP, h = r[3] - GAP;
    if (w < 2 || h < 2) return;
    const color = colorOf(n, i);
    const el = document.createElement(n.children ? 'button' : 'div');
    el.className = 'tile' + (n.children ? '' : ' file');
    el.style.cssText = `left:${x}px;top:${y}px;width:${w}px;height:${h}px;background:${color}`;
    el.node = n;
    if (n.children) {
      el.type = 'button';
      el.setAttribute('aria-label', `${n.name}, ${fmtSize(n.size)}${L('. İçine gir', '. Open')}`);
      el.addEventListener('click', () => go(n));
    }
    if (w > 44 && h > 18) {
      const l = document.createElement('div');
      l.className = 'lbl';
      l.innerHTML = esc(n.name) + (w > 150 ? `<small>${fmtSize(n.size)}</small>` : '');
      el.appendChild(l);
    }
    if (n.children) nest(el, n, 4, HEAD, w - 8, h - HEAD - 4, color, 1);
    frag.appendChild(el);
  });
  mapEl.replaceChildren(frag);
  renderCrumbs();
}

function renderCrumbs() {
  const chain = [];
  for (let x = current; x; x = x.parent) chain.unshift(x);
  crumbsEl.replaceChildren(...chain.flatMap((n, i) => {
    const b = document.createElement('button');
    b.type = 'button';
    b.textContent = n.name;
    if (n === current) b.setAttribute('aria-current', 'location');
    else b.addEventListener('click', () => go(n));
    if (i === 0) return [b];
    const s = document.createElement('span');
    s.textContent = '›';
    s.setAttribute('aria-hidden', 'true');
    return [s, b];
  }));
  if (!scanning) statLine();
}
function statLine() {
  statEl.textContent = `${fmtSize(current.size)}, ${nf0.format(current.files)} ${L('dosya', 'files')}` +
    (current === DRIVE ? L(`, 476 GB'lık diskin ${pct(DRIVE.size / (476 * GB) * 100)}'i dolu`, `, ${pct(DRIVE.size / (476 * GB) * 100)} of a 476 GB disk`)
      : L(`, sürücünün ${pct(current.size / DRIVE.size * 100)}'i`, `, ${pct(current.size / DRIVE.size * 100)} of the drive`));
}

function go(n) { current = n; render(); hideTip(); }

// hover readout
mapEl.addEventListener('pointermove', e => {
  const t = e.target.closest('.in, .tile');
  if (!t || !t.node) return hideTip();
  const n = t.node;
  tip.innerHTML = `<b>${esc(pathOf(n))}</b>${fmtSize(n.size)}<span>, ${L(`buradakinin ${pct(n.size / current.size * 100)}'i`, `${pct(n.size / current.size * 100)} of this folder`)}` +
    (n.children ? `, ${nf0.format(n.files)} ${L('dosya', 'files')}` : `, ${CAT[n.cat][0]}`) + '</span>';
  const x = Math.min(e.clientX + 14, innerWidth - tip.offsetWidth - 8);
  const y = e.clientY + 18 + tip.offsetHeight > innerHeight ? e.clientY - tip.offsetHeight - 12 : e.clientY + 18;
  tip.style.transform = `translate(${x}px, ${y}px)`;
  tip.style.opacity = 1;
});
mapEl.addEventListener('pointerleave', hideTip);
function hideTip() { tip.style.opacity = 0; }

document.getElementById('legend').innerHTML =
  `<span><i style="background:${PALETTE[0]}"></i>${L('Klasör', 'Folder')}</span>` +
  Object.values(CAT).map(([n, c]) => `<span><i style="background:${c}"></i>${n}</span>`).join('');

render();
new ResizeObserver(() => render()).observe(mapEl);

// first paint: a short "scan" while the map wipes in
if (scanning) {
  mapEl.classList.add('reveal');
  const t0 = performance.now(), dur = 1400;
  (function tick(now) {
    const p = Math.min(1, (now - t0) / dur), e = 1 - Math.pow(1 - p, 3);
    statEl.textContent = L('MFT okunuyor… ', 'Reading the MFT… ') + nf0.format(Math.round(1284512 * e)) + L(' kayıt', ' records');
    if (p < 1) return requestAnimationFrame(tick);
    statEl.textContent = L('1.284.512 kayıt okundu', '1,284,512 records read');
    setTimeout(() => { scanning = false; statLine(); }, 1600);
  })(t0);
}

// ---------- screenshots ----------
const SHOTS = [
  { id: 'agac', tab: L('Klasör ağacı', 'Folder tree'),
    title: L('Solda ağaç, sağda ayrıntılar', 'The tree on the left, the details on the right'),
    text: L('Klasörler boyuta göre sıralanır; her adın arkasındaki çubuk, üst klasördeki payını gösterir. Sağdaki bölme seçili klasörü harita, içerik, türler ve en büyük dosyalarla anlatır.', 'Folders are sorted by size, and the bar behind each name is its share of the parent. The pane on the right explains the selected folder with a map, its contents, file types and largest files.'),
    list: L(['Gerçek boyut, dosya ve alt klasör sayısı ayrı sütunlarda', 'Ağacı 1–4 düzeye kadar tek tıkla açma, ağaç içinde filtreleme', 'Sağ tıkla Gezgin\'de göster, Geri Dönüşüm\'e taşı, yalnızca bu klasörü tara'], ['Size, file count and subfolder count in their own columns', 'Expand the tree 1–4 levels in one click, or filter it', 'Right-click to show in File Explorer, move to the Recycle Bin or rescan just that folder']) },
  { id: 'arama', tab: L('Gelişmiş arama', 'Advanced search'),
    title: L('Bir milyon dosyada anında arama', 'Search a million files at once'),
    text: L('Sorgu bellekteki indeks üzerinde paralel çalışır. Sonuçlar boyuta, tarihe ya da yola göre sıralanır ve CSV olarak dışa aktarılabilir.', 'Queries run in parallel on the index in memory. Sort the results by size, date or path, and export them as CSV.'),
    list: L(['Joker karakter, düzenli ifade ve tam yol desenleri', 'Boyut, tarih, tür, öznitelik ve konum filtreleri', 'Sonuçlar üzerinde toplu silme'], ['Wildcards, regular expressions and full path patterns', 'Filters for size, date, type, attributes and location', 'Delete results in bulk']) },
  { id: 'temizlik', tab: L('Temizlik ve türler', 'Cleanup and types'),
    title: L('Ne kadar yer açabileceğinizi görün', 'See how much space you can free'),
    text: L('Bilinen önbellekler, derleme çıktıları ve geçici dosyalar tek listede toplanır. Her biri için ne olduğu ve silmenin güvenli olup olmadığı yazılır.', 'Known caches, build output and temporary files in one list. Each entry says what it is and whether it is safe to delete.'),
    list: L(['Dosya türlerine göre dağılım', 'İçerik karşılaştıran kopya bulucu', 'Güvenli, gözden geçir, dokunma etiketleri'], ['Space used by file type', 'A duplicate finder that compares contents', 'Labels: safe, review, leave alone']) },
  { id: 'degisimler', tab: L('Değişimler', 'Changes'),
    title: L('Son taramadan beri ne büyüdü?', 'What has grown since the last scan?'),
    text: L('Aynı klasörün iki taraması karşılaştırılır. Büyüyen, eklenen ve silinen klasörler fark büyüklüğüne göre sıralanmış bir ağaç olarak gelir.', 'Compares two scans of the same folder. What grew, was added or was deleted comes as a tree sorted by the size of the difference.'),
    list: L(['Her tarama kendiliğinden geçmişe kaydedilir', 'Arka plan izlemesinin uyarıları bu sayfayı açar', 'Komut satırında: boyut diff'], ['Every scan is saved to the history', 'Alerts from background monitoring open this page', 'On the command line: boyut diff']) },
];
const shotSrc = s => `ekran-${s.id}.png`; // next to each page, in its language
const tabsEl = document.getElementById('tabs'), img = document.getElementById('shotImg'), cap = document.getElementById('shotCap');
SHOTS.forEach((s, i) => {
  const b = document.createElement('button');
  b.type = 'button';
  b.setAttribute('role', 'tab');
  b.textContent = s.tab;
  b.addEventListener('click', () => showShot(i));
  b.addEventListener('keydown', e => {
    const d = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
    if (!d) return;
    const j = (i + d + SHOTS.length) % SHOTS.length;
    showShot(j);
    tabsEl.children[j].focus();
  });
  tabsEl.appendChild(b);
});
function showShot(i) {
  const s = SHOTS[i];
  [...tabsEl.children].forEach((b, j) => { b.setAttribute('aria-selected', i === j); b.tabIndex = i === j ? 0 : -1; });
  img.src = shotSrc(s);
  img.alt = L(`Boyut uygulaması, ${s.tab} ekranı`, `The Boyut app, ${s.tab} page`);
  cap.innerHTML = `<h3>${s.title}</h3><p>${s.text}</p><ul>${s.list.map(x => `<li>${x}</li>`).join('')}</ul>`;
}
showShot(0);
addEventListener('load', () => SHOTS.forEach(s => { new Image().src = shotSrc(s); }));

// ---------- speed bars (numbers from the README "Ölçümler" table) ----------
const BARS = [
  [L('İndeksi kurma, toplamlar ve sıralama dahil', 'Building the index, with totals and sorting'), 1.5],
  [L('Temizlik analizi, tüm kurallar', 'Cleanup analysis, all rules'), 1.1],
  [L('Tam yol deseni', 'Full path pattern') + ' <code>**\\Klasör_1*\\*.log</code>', .8],
  [L('Taramayı kaydetme (34 MB)', 'Saving a scan (34 MB)'), .5],
  [L('Taramayı yükleme', 'Loading a scan'), .45],
  [L('Silinenleri indeksten çıkarma', 'Removing deleted items from the index'), .17],
  [L('Düzenli ifade araması', 'Regular expression search'), .14],
  ['<code>type:image size:>1mb</code>', .1],
];
document.getElementById('bars').innerHTML = BARS.map(([q, s]) => {
  const w = s / 1.9 * 100;
  return `<li><span class="q">${q}</span><span class="track"><span class="fill" style="width:${w}%"></span><span class="v" style="left:${w}%">${nf1.format(s)} ${L('sn', 's')}</span></span></li>`;
}).join('');

// ---------- query console: a subset of src/Boyut.Core/Search/Query.cs ----------
const ALL = [];
(function walk(n) { for (const c of n.children || []) { ALL.push(c); walk(c); } })(DRIVE);

const fold = s => s.toLocaleLowerCase('tr').normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/ı/g, 'i');
const KEY = { size: 'size', boyut: 'size', ext: 'ext', uzanti: 'ext', type: 'type', tur: 'type', kind: 'kind', in: 'in', konum: 'in' };
const LATER = ['modified', 'tarih', 'age', 'yas', 'attr', 'oznitelik'];
const TYPES = {
  video: 'video', film: 'video', audio: 'audio', ses: 'audio', muzik: 'audio', image: 'image', gorsel: 'image', resim: 'image', foto: 'image',
  document: 'doc', belge: 'doc', archive: 'archive', arsiv: 'archive', diskimage: 'disk', diskimaji: 'disk', iso: 'disk', code: 'code', kod: 'code',
  executable: 'exe', uygulama: 'exe', program: 'exe', game: 'game', oyun: 'game', system: 'sys', sistem: 'sys', other: 'other', diger: 'other',
};

// glob → regex: * and ? stay inside one path segment, ** crosses them; a bare word matches anywhere in the name
function globRe(g) {
  if (!/[*?[]/.test(g)) g = `*${g}*`;
  let r = '';
  for (let i = 0; i < g.length; i++) {
    const c = g[i];
    if (c === '*' && g[i + 1] === '*') { r += '(?:.*\\\\)?'; i++; if (g[i + 1] === '\\') i++; }
    else if (c === '*') r += '[^\\\\]*';
    else if (c === '?') r += '[^\\\\]';
    else if (c === '[') { const e = g.indexOf(']', i); if (e > i) { r += g.slice(i, e + 1); i = e; } else r += '\\['; }
    else r += c.replace(/[.+^${}()|\]\\]/g, '\\$&');
  }
  return new RegExp('^' + r + '$', 'i');
}
function parseSize(s) {
  const m = /^(\d+(?:[.,]\d+)?)\s*(b|kb|mb|gb|tb)?$/i.exec(s);
  return m ? parseFloat(m[1].replace(',', '.')) * { b: 1, kb: KB, mb: MB, gb: GB, tb: GB * 1024 }[(m[2] || 'b').toLowerCase()] : null;
}
const tokenize = q => q.match(/-?(?:[^\s"]*"[^"]*"[^\s"]*|[^\s"]+)/g) || [];

function compile(q) {
  const tests = [], words = [];
  for (let tok of tokenize(q.trim())) {
    const neg = tok.length > 1 && tok.startsWith('-');
    if (neg) tok = tok.slice(1);
    tok = tok.replace(/"/g, '');
    const m = /^([^:\\*?]+):(.*)$/.exec(tok);
    const key = m && KEY[fold(m[1])];
    let t, w;
    if (key === 'size') {
      const v = m[2];
      if (['empty', 'bos'].includes(fold(v))) { t = n => n.size === 0; w = L('boş', 'empty'); }
      else if (v.includes('..')) {
        const [a, b] = v.split('..').map(parseSize);
        if (a == null || b == null) throw L(`"${v}" anlaşılmadı. Örnek: size:10mb..500mb`, `"${v}" is not a size. Example: size:10mb..500mb`);
        t = n => n.size >= a && n.size <= b; w = L(`${fmtSize(a)} ile ${fmtSize(b)} arası`, `between ${fmtSize(a)} and ${fmtSize(b)}`);
      } else {
        const op = /^[<>]=?/.exec(v)?.[0] ?? '>=', x = parseSize(v.slice(/^[<>]/.test(v) ? op.length : 0));
        if (x == null) throw L(`"${v}" anlaşılmadı. Örnek: size:>1gb`, `"${v}" is not a size. Example: size:>1gb`);
        t = { '>': n => n.size > x, '>=': n => n.size >= x, '<': n => n.size < x, '<=': n => n.size <= x }[op];
        w = op.startsWith('>') ? L(`${fmtSize(x)} üstü`, `over ${fmtSize(x)}`) : L(`${fmtSize(x)} altı`, `under ${fmtSize(x)}`);
      }
    } else if (key === 'ext') {
      const set = m[2].split(',').map(e => fold(e.replace(/^\*?\./, '')));
      t = n => !n.children && set.includes(fold(n.name.split('.').pop())); w = L('uzantısı ', 'extension ') + set.join(', ');
    } else if (key === 'type') {
      const cats = m[2].split(',').map(x => TYPES[fold(x).replace(/\s/g, '')]);
      if (cats.includes(undefined)) throw L(`"${m[2]}" bilinen bir tür değil. Örnek: video, görsel, belge, arşiv, kod, oyun`, `"${m[2]}" is not a known type. Try video, image, document, archive, code, game`);
      t = n => !n.children && cats.includes(n.cat); w = cats.map(c => CAT[c][0].toLocaleLowerCase(LOCALE)).join(L(' ya da ', ' or '));
    } else if (key === 'kind') {
      const dir = ['dir', 'folder', 'klasor'].includes(fold(m[2]));
      t = n => !!n.children === dir; w = dir ? L('yalnızca klasörler', 'folders only') : L('yalnızca dosyalar', 'files only');
    } else if (key === 'in') {
      // in: matches anywhere in the folder path, so * may cross folders here
      const g = /[*?]/.test(m[2]) ? m[2] : `*\\${m[2]}\\*`;
      const re = new RegExp('^' + g.replace(/[.+^${}()|[\]\\]/g, '\\$&').replace(/\*/g, '.*').replace(/\?/g, '.') + '$', 'i');
      t = n => re.test(pathOf(n.parent) + '\\'); w = L(`${m[2]} içinde`, `inside ${m[2]}`);
    } else if (m && LATER.includes(fold(m[1]))) {
      throw L(`${m[1]}: uygulamada çalışır. Bu örnek sürücüde tarih ve öznitelik bilgisi yok.`, `${m[1]}: works in the app. This sample drive has no dates or attributes.`);
    } else {
      const res = tok.split(';').filter(Boolean).map(g => [globRe(g), g.includes('\\')]);
      t = n => res.some(([re, full]) => re.test(full ? pathOf(n) : n.name));
      w = L('adı ', 'name ') + tok.split(';').filter(Boolean).join(L(' ya da ', ' or '));
    }
    tests.push(neg ? n => !t(n) : t);
    words.push(neg ? L(`${w} hariç`, `not ${w}`) : w);
  }
  return { test: n => tests.every(f => f(n)), words };
}

const qEl = document.getElementById('q'), resEl = document.getElementById('results'), expEl = document.getElementById('qexplain');
const chipsEl = document.getElementById('chips');
const EXAMPLES = ['type:video size:>1gb', '**\\node_modules', '*.iso;*.vhdx', 'in:Steam size:>5gb', L('type:görsel -*.png', 'type:image -*.png'), 'kind:dir size:10gb..50gb', 'ext:pak,vpk', L('in:AppData type:sistem', 'in:AppData type:system')];
chipsEl.innerHTML = EXAMPLES.map(e => `<button type="button">${esc(e)}</button>`).join('');
chipsEl.addEventListener('click', e => { const b = e.target.closest('button'); if (b) { qEl.value = b.textContent; run(); } });

function run() {
  const q = qEl.value;
  [...chipsEl.children].forEach(b => b.setAttribute('aria-pressed', b.textContent === q));
  if (!q.trim()) { expEl.textContent = L('Bir sorgu yazın.', 'Type a query.'); resEl.replaceChildren(); return; }
  let c;
  try { c = compile(q); } catch (err) { expEl.innerHTML = `<b>${esc(String(err))}</b>`; resEl.replaceChildren(); return; }
  const t0 = performance.now();
  const hits = ALL.filter(c.test).sort((a, b) => b.size - a.size);
  const ms = performance.now() - t0;
  // don't double count: a folder hit already contains its file hits
  const total = hits.filter(n => !hits.includes(n.parent)).reduce((s, n) => s + n.size, 0);
  expEl.innerHTML = L(`<b>${nf0.format(hits.length)} sonuç, toplam ${fmtSize(total)}.</b> Aranan: ${esc(c.words.join(', '))}. ${nf0.format(ALL.length)} öğe ${nf1.format(Math.max(ms, .1))} ms'de tarandı.`,
    `<b>${nf0.format(hits.length)} ${hits.length === 1 ? 'result' : 'results'}, ${fmtSize(total)} in total.</b> Looking for: ${esc(c.words.join(', '))}. ${nf0.format(ALL.length)} items searched in ${nf1.format(Math.max(ms, .1))} ms.`);
  resEl.innerHTML = hits.length
    ? hits.slice(0, 50).map(n => `<li><i style="background:${n.children ? PALETTE[0] : CAT[n.cat][1]}"></i><span class="p" title="${esc(pathOf(n))}"><bdi>${esc(pathOf(n.parent))}\\<em>${esc(n.name)}</em></bdi></span><span class="s">${fmtSize(n.size)}</span></li>`).join('')
    : `<li class="empty">${L('Bu sorguya uyan bir şey yok.', 'Nothing matches this query.')}</li>`;
}
document.getElementById('qform').addEventListener('submit', e => { e.preventDefault(); run(); });
qEl.addEventListener('input', () => { clearTimeout(run.t); run.t = setTimeout(run, 120); });
run();

// ---------- copy ----------
document.getElementById('copy').addEventListener('click', async e => {
  const b = e.currentTarget;
  try { await navigator.clipboard.writeText(document.getElementById('cli').innerText); b.textContent = L('Kopyalandı', 'Copied'); }
  catch { b.textContent = L('Kopyalanamadı', 'Copy failed'); }
  setTimeout(() => (b.textContent = L('Kopyala', 'Copy')), 1800);
});

// ---------- the download button follows the processor (Chromium browsers tell; others keep x64) ----------
navigator.userAgentData?.getHighEntropyValues?.(['architecture', 'platform']).then(({ architecture, platform }) => {
  if (platform !== 'Windows' || architecture !== 'arm') return;
  const a = document.getElementById('get');
  a.href = a.href.replace('win-x64', 'win-arm64');
  a.lastElementChild.textContent = L('Windows ARM64 için indir', 'Download for Windows ARM64');
}).catch(() => { });
