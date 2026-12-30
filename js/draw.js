// 畫面。全部用程式畫，沒有圖檔。只讀遊戲狀態，不改規則。
const VIEW_W = CELL_W * TILE, VIEW_H = CELL_H * TILE;
const FONT = '"Noto Sans TC", "PingFang TC", "Microsoft JhengHei", sans-serif';
const COLOR = {
  edge: '#4f8f83', edgeLit: '#8fd0b8', rust: '#c4532a', rustLit: '#f08a4b',
  rustDark: '#6e2a1c', acid: '#b9e04a', glow: '#fff0b8', steel: '#b8cfc9', steelDark: '#5f7f7c', ink: '#0a1a1c',
  text: '#f2f7ee', soft: '#a9c9c0', danger: '#ff7a59',
};
// 越往下水越深，底色越暗
const DEPTH = [['#2c6a68', '#123638'], ['#235a60', '#0f2d33'], ['#1c4854', '#0b222b']];

// 每一段牆的顏色。房間資料的 look 決定用哪一組，沒寫就是水廠。
const LOOKS = {
  plant: { wall: '#17383a', wallDark: '#0f2729', edge: '#4f8f83', edgeLit: '#8fd0b8', left: '#2d615c' },
  vein: { wall: '#1b3450', wallDark: '#0f2036', edge: '#4d7fa8', edgeLit: '#9fd0ea', left: '#2b4f73' },
  still: { wall: '#34351f', wallDark: '#1e2013', edge: '#8c8646', edgeLit: '#d2c777', left: '#565633' },
  deep: { wall: '#2c4a55', wallDark: '#1a2f38', edge: '#8fb7bd', edgeLit: '#e2f5f2', left: '#466873' },
  dorm: { wall: '#3b3040', wallDark: '#261f2b', edge: '#a07f5c', edgeLit: '#e0c08a', left: '#5c4a58' },
};

const noise = (x, y) => { const n = Math.sin(x * 127.1 + y * 311.7) * 43758.5453; return n - Math.floor(n); };

function createView(canvas, makeCanvas) {
  return {
    canvas, ctx: canvas.getContext('2d'), makeCanvas,
    dark: makeCanvas(VIEW_W / 2, VIEW_H / 2), layer: null, layerKey: '', bits: [], t: 0, calm: false,
  };
}

function box(c, x, y, w, h, color) { c.fillStyle = color; c.fillRect(x, y, w, h); }
function dot(c, x, y, r, color) { c.fillStyle = color; c.beginPath(); c.arc(x, y, r, 0, 7); c.fill(); }
function line(c, pts, color, width) {
  c.strokeStyle = color; c.lineWidth = width; c.lineCap = c.lineJoin = 'round';
  c.beginPath(); pts.forEach(([x, y], i) => i ? c.lineTo(x, y) : c.moveTo(x, y)); c.stroke();
}
function round(c, x, y, w, h, r, color) { c.fillStyle = color; c.beginPath(); c.roundRect(x, y, w, h, r); c.fill(); }
function text(c, s, x, y, size, color, align = 'left', weight = 500) {
  c.font = `${weight} ${size}px ${FONT}`; c.textAlign = align; c.textBaseline = 'middle'; c.fillStyle = color; c.fillText(s, x, y);
}

function drawFrame(view, g, dt) {
  const { canvas, ctx: c } = view, k = canvas.width / VIEW_W;
  view.t += dt;
  c.setTransform(k, 0, 0, k, 0, 0);
  const shake = view.calm ? 0 : g.shake * g.shake * 5;
  const cx = g.cam.x + (Math.random() - 0.5) * shake, cy = g.cam.y + (Math.random() - 0.5) * shake;
  addBits(view, g, dt);

  drawBackdrop(c, g, cx, cy, view.t);
  c.save();
  c.translate(-cx, -cy);
  drawBehind(c, g, view.t);
  c.restore();
  drawTiles(view, g, cx, cy, k);
  c.save();
  c.translate(-cx, -cy);
  drawAcid(c, g, cx, view.t);
  drawBugs(c, g, cx, view.t);
  drawTide(c, g, cx, view.t);
  if (g.pump) drawPump(c, g, g.pump, view.t);
  if (g.room.id === 'bottom') drawBottom(c, g, view.t);
  if (g.brush) drawBrush(c, g.brush, view.t);
  for (const f of g.foes) drawFoe(c, f, g);
  if (g.boss) drawBoss(c, g.boss, view.t);
  if (g.roll) drawRoll(c, g.roll, g, view.t);
  for (const d of g.drops) drawSparkDrop(c, d, view.t);
  if (g.day || g.pages === STORY.flee.found) drawTown(c, g, view.t);
  if (g.mode !== 'dead') drawHero(c, dark(g) ? g.hero : { ...g.hero, out: false }, view.t);
  if (g.flee) drawFlood(c, g, cx, view.t);
  for (const s of g.shots) drawShot(c, s, view.t);
  drawBits(c, view.bits);
  c.restore();
  drawLight(view, g, cx, cy);
  drawHud(c, g, view.t);
  if (g.fade > 0) { c.globalAlpha = Math.min(1, g.fade); box(c, 0, 0, VIEW_W, VIEW_H, COLOR.ink); c.globalAlpha = 1; }
  if (g.valve?.state === 'hold' && g.mode === 'play') drawHold(c, g);
  if (g.mode === 'map') drawMap(c, g, view.t);
  if (g.mode === 'pause') drawPanel(c, '暫停', ['← → 移動　空白鍵 跳　X 攻擊' + (g.hero.hasDash ? '　C 衝刺' : '') + (g.hero.hasBoost ? '　↑+C 往上噴' : '') + (g.hero.hasShade ? '　V 遮燈' : ''), '↑ 使用　↓ 從平台往下　M 地圖　N 靜音' + (g.taken.has('voice') ? '　B 放錄音' : ''), 'Esc 繼續']);
  if (g.mode === 'got') drawGot(c, g, view.t);
  if (g.mode === 'dead') { c.globalAlpha = Math.min(0.85, g.modeT); box(c, 0, 0, VIEW_W, VIEW_H, COLOR.ink); c.globalAlpha = 1; text(c, '沒電了', VIEW_W / 2, VIEW_H / 2, 20, COLOR.text, 'center', 700); }
  if (g.mode === 'tell') drawTell(c, g, view.t);
  if (g.mode === 'end') drawEnd(c, g);
}

// ---- 背景 ----

function drawBackdrop(c, g, cx, cy, t) {
  if (g.room.look === 'dorm') return drawDormWall(c, cx, cy);
  if (g.room.look === 'vein') return drawCave(c, cx, cy, t);
  if (g.room.look === 'still') return drawChannel(c, g, cx, cy, t);
  if (g.room.look === 'deep') return drawDeep(c, g, cx, cy, t);
  const depth = Math.min(2, Math.max(0, Math.round(cy / VIEW_H)));
  const sky = c.createLinearGradient(0, 0, 0, VIEW_H);
  sky.addColorStop(0, DEPTH[depth][0]);
  sky.addColorStop(1, DEPTH[depth][1]);
  c.fillStyle = sky;
  c.fillRect(0, 0, VIEW_W, VIEW_H);
  // 遠處的水塔和拱門
  for (const [speed, gap, color, seed] of [[0.25, 150, 'rgba(12,42,46,.45)', 3], [0.5, 118, 'rgba(10,32,36,.6)', 9]]) {
    const off = cx * speed, first = Math.floor(off / gap) - 1;
    for (let i = first; i < first + VIEW_W / gap + 3; i++) {
      const x = i * gap - off, n = noise(i, seed), y = -((cy * speed) % 40);
      c.fillStyle = color;
      if (n < 0.4) {
        c.beginPath(); c.roundRect(x, 40 + y + n * 60, 56, 400, 10); c.fill();
        for (let r = 0; r < 5; r++) box(c, x - 3, 62 + y + n * 60 + r * 44, 62, 5, color);
      } else if (n < 0.75) {
        c.beginPath(); c.rect(x, -20, 84, 340); c.moveTo(x + 14, 340); c.lineTo(x + 14, 120 + y); c.arc(x + 42, 120 + y, 28, Math.PI, 0); c.lineTo(x + 70, 340); c.closePath(); c.fill('evenodd');
      } else {
        c.strokeStyle = color; c.lineWidth = 12; c.beginPath(); c.arc(x + 40, 130 + y, 38, 0, 7); c.stroke();
        c.lineWidth = 6;
        for (let s = 0; s < 3; s++) { const a = s * Math.PI / 3 + t * 0.12; c.beginPath(); c.moveTo(x + 40 - Math.cos(a) * 38, 130 + y - Math.sin(a) * 38); c.lineTo(x + 40 + Math.cos(a) * 38, 130 + y + Math.sin(a) * 38); c.stroke(); }
        box(c, x + 34, 170 + y, 12, 300, color);
      }
    }
  }
}

// 水脈的背景：岩洞、石柱，遠處有水流過的反光
function drawCave(c, cx, cy, t) {
  const sky = c.createLinearGradient(0, 0, 0, VIEW_H);
  sky.addColorStop(0, '#1d4768'); sky.addColorStop(1, '#0f2a47');
  c.fillStyle = sky; c.fillRect(0, 0, VIEW_W, VIEW_H);
  for (const [speed, gap, color, seed] of [[0.2, 74, 'rgba(16,44,72,.75)', 31], [0.45, 92, 'rgba(10,30,52,.85)', 37]]) {
    const off = cx * speed, first = Math.floor(off / gap) - 1, up = (cy * speed) % 30;
    for (let i = first; i < first + VIEW_W / gap + 3; i++) {
      const x = i * gap - off, n = noise(i, seed), top = 50 + n * 90 - up, low = 215 - noise(i, seed + 1) * 80 - up;
      c.fillStyle = color;
      c.beginPath(); c.moveTo(x, -10); c.lineTo(x + 52, -10); c.quadraticCurveTo(x + 32, top * 0.6, x + 26, top); c.quadraticCurveTo(x + 20, top * 0.6, x, -10); c.fill();
      c.beginPath(); c.moveTo(x + 24, 320); c.lineTo(x + 92, 320); c.quadraticCurveTo(x + 68, low + 40, x + 60, low); c.quadraticCurveTo(x + 50, low + 40, x + 24, 320); c.fill();
    }
    if (seed === 31) for (let i = 0; i < 16; i++) {
      const w = 20 + noise(i, 3) * 40, x = ((i * 67 + t * 9 - cx * 0.3) % (VIEW_W + 80) + VIEW_W + 80) % (VIEW_W + 80) - 60;
      box(c, x, 196 + noise(i, 8) * 60, w, 1.4, 'rgba(150,215,240,.28)');
    }
  }
}

// 死水段的背景：磚拱水道。水在流的時候整片往右跑，停了就只剩一層浮渣
function drawChannel(c, g, cx, cy, t) {
  const clean = g.world.clean, sky = c.createLinearGradient(0, 0, 0, VIEW_H);
  sky.addColorStop(0, clean ? '#4a6a55' : '#585a30'); sky.addColorStop(1, clean ? '#23423f' : '#2e3019');
  c.fillStyle = sky; c.fillRect(0, 0, VIEW_W, VIEW_H);
  const gap = 132, off = cx * 0.4, first = Math.floor(off / gap) - 1, up = (cy * 0.4) % 24;
  for (let i = first; i < first + 6; i++) {
    const x = i * gap - off;
    c.fillStyle = 'rgba(26,28,14,.6)';
    c.beginPath(); c.rect(x, -20, gap, 240); c.moveTo(x + 16, 220); c.lineTo(x + 16, 118 - up); c.arc(x + 66, 118 - up, 50, Math.PI, 0); c.lineTo(x + 116, 220); c.closePath(); c.fill('evenodd');
    // 水閘
    box(c, x + 34, 96 - up + noise(i, 12) * 40, 64, 130, 'rgba(30,30,16,.55)');
    for (let k = 0; k < 4; k++) box(c, x + 38 + k * 16, 100 - up + noise(i, 12) * 40, 3, 120, 'rgba(16,16,8,.5)');
  }
  const y = 176 - up;
  box(c, 0, y, VIEW_W, 200, clean ? 'rgba(64,130,128,.5)' : 'rgba(92,84,34,.55)');
  if (g.world.flow) for (let i = 0; i < 26; i++) {
    const w = 26 + noise(i, 3) * 46, x = ((i * 83 + t * (170 + noise(i, 5) * 90) - cx * 0.4) % (VIEW_W + 90) + VIEW_W + 90) % (VIEW_W + 90) - 80;
    box(c, x, y + 3 + noise(i, 7) * 90, w, 1.6, clean ? 'rgba(190,240,230,.5)' : 'rgba(226,214,140,.45)');
  } else for (let i = 0; i < 14; i++) {
    const x = ((i * 61 - cx * 0.4) % (VIEW_W + 40) + VIEW_W + 40) % (VIEW_W + 40) - 20;
    c.fillStyle = 'rgba(150,84,40,.4)'; c.beginPath(); c.ellipse(x, y + 4 + noise(i, 9) * 70, 13 + noise(i, 2) * 12, 2.4, 0, 0, 7); c.fill();
  }
}

// 井底的背景：水很清，看得到圓石頭和從上面照下來的光
function drawDeep(c, g, cx, cy, t) {
  const pull = g.room.id === 'bottom' && g.valve, sky = c.createLinearGradient(0, 0, 0, VIEW_H);
  sky.addColorStop(0, pull ? '#5d6f6a' : '#5f9fa6'); sky.addColorStop(1, pull ? '#2c3f42' : '#25545f');
  c.fillStyle = sky; c.fillRect(0, 0, VIEW_W, VIEW_H);
  for (let i = 0; i < 6; i++) {
    const x = ((i * 97 - cx * 0.2) % (VIEW_W + 120) + VIEW_W + 120) % (VIEW_W + 120) - 60, w = 16 + noise(i, 4) * 26, a = pull ? 0.05 : 0.1 + Math.sin(t * 0.7 + i) * 0.03;
    c.fillStyle = `rgba(226,250,244,${a})`; c.beginPath(); c.moveTo(x, -10); c.lineTo(x + w, -10); c.lineTo(x + w - 46, 290); c.lineTo(x - 70, 290); c.fill();
  }
  for (const [speed, gap, color, seed, base] of [[0.25, 46, 'rgba(44,96,106,.8)', 51, 214], [0.5, 62, 'rgba(30,70,80,.9)', 57, 236]]) {
    const off = cx * speed, first = Math.floor(off / gap) - 1, up = (cy * speed) % 26;
    for (let i = first; i < first + VIEW_W / gap + 3; i++) {
      const n = noise(i, seed), x = i * gap - off, q = 20 + n * 22;
      c.fillStyle = color; c.beginPath(); c.ellipse(x + 20, base - up + n * 10, q, q * 0.72, 0, 0, 7); c.fill();
      c.fillStyle = 'rgba(190,232,230,.14)'; c.beginPath(); c.ellipse(x + 14, base - up + n * 10 - q * 0.36, q * 0.5, q * 0.16, -0.2, 0, 7); c.fill();
    }
    box(c, 0, base - up + 14, VIEW_W, 200, color);
  }
  if (!pull) for (let i = 0; i < 12; i++) { const k = (t * 0.12 + noise(i, 1)) % 1; c.globalAlpha = 0.5 * (1 - k); dot(c, ((i * 53 - cx * 0.3) % VIEW_W + VIEW_W) % VIEW_W + Math.sin(t + i) * 4, 250 - k * 230, 1.2 + noise(i, 2) * 1.6, '#e2f5f2'); c.globalAlpha = 1; }
}

// 宿舍的背景：灰泥牆、木頭牆裙，掛著沒帶走的工作服
function drawDormWall(c, cx, cy) {
  const sky = c.createLinearGradient(0, 0, 0, VIEW_H);
  sky.addColorStop(0, '#5b4a5c'); sky.addColorStop(1, '#3a2f42');
  c.fillStyle = sky; c.fillRect(0, 0, VIEW_W, VIEW_H);
  const gap = 96, off = cx * 0.55, first = Math.floor(off / gap) - 1, base = 176 - ((cy * 0.55) % 60);
  for (let i = first; i < first + 8; i++) {
    const x = i * gap - off, n = noise(i, 21);
    box(c, x, -10, 7, 300, 'rgba(30,22,36,.55)');
    if (n < 0.4) {
      c.fillStyle = 'rgba(30,22,36,.5)'; c.beginPath(); c.roundRect(x + 26, base - 92, 48, 200, [24, 24, 0, 0]); c.fill();
    } else if (n < 0.75) {
      box(c, x + 20, base - 74, 62, 3, 'rgba(24,18,30,.8)');
      for (let k = 0; k < 3; k++) if (noise(i, k) > 0.35) {
        const px = x + 30 + k * 20;
        c.fillStyle = 'rgba(28,40,52,.75)'; c.beginPath(); c.moveTo(px - 3, base - 71); c.lineTo(px + 3, base - 71); c.lineTo(px + 9, base - 58); c.lineTo(px + 6, base - 24); c.lineTo(px - 6, base - 24); c.lineTo(px - 9, base - 58); c.fill();
      }
    } else {
      c.strokeStyle = 'rgba(24,18,30,.6)'; c.lineWidth = 8; c.beginPath(); c.moveTo(x + 50, -10); c.lineTo(x + 50, base - 60); c.lineTo(x + 100, base - 60); c.stroke();
    }
  }
  box(c, 0, base, VIEW_W, 300, 'rgba(36,24,30,.55)');
  box(c, 0, base, VIEW_W, 3, 'rgba(160,127,92,.35)');
  for (let i = Math.floor(off / 24); i < off / 24 + 22; i++) box(c, i * 24 - off, base + 3, 1.5, 300, 'rgba(20,14,22,.5)');
}

// 站在角色後面的東西：壁燈、充電站、寶物台、總閥、閘門
function drawBehind(c, g, t) {
  const r = g.room;
  for (const m of g.world.markers) {
    if (m.room !== r) continue;
    const x = m.tx * TILE + 8, y = (m.ty + 1) * TILE;
    if (m.ch === 'L') {
      line(c, [[x, y - 26], [x, y - 15]], COLOR.steelDark, 1.5);
      round(c, x - 5, y - 16, 10, 3, 1, COLOR.steelDark);
      round(c, x - 4, y - 13, 8, 9, 3, COLOR.glow);
      round(c, x - 5, y - 5, 10, 2, 1, COLOR.steelDark);
    }
    if (m.ch === 'S') {
      const on = g.respawn && Math.abs(g.respawn.x - x) < 12 && Math.abs(g.respawn.y - y) < 40;
      round(c, x - 20, y - 6, 40, 6, 2, COLOR.steelDark);
      round(c, x - 15, y - 40, 30, 35, 6, '#214b4b');
      round(c, x - 11, y - 36, 22, 18, 4, on ? '#ffe9a0' : '#3b6f6a');
      for (let i = 0; i < 3; i++) box(c, x - 7 + i * 5, y - 32 + (on ? Math.sin(t * 4 + i) * 1.5 : 3), 3, 10, on ? COLOR.rustLit : '#1c4040');
      line(c, [[x - 15, y - 14], [x - 22, y - 20], [x - 22, y - 60]], COLOR.rust, 2.5);
      line(c, [[x + 15, y - 14], [x + 22, y - 20], [x + 22, y - 60]], COLOR.rust, 2.5);
    }
    // 貓不肯進宿舍，總閥打開後坐在鐵門外面看著裡面
    if (m.ch === 'V' && g.done) { c.save(); c.translate(x - 40, 0); c.scale(-1, 1); drawCat(c, 0, y, true, t); c.restore(); }
    if (m.ch === 'S' && !r.look) drawCat(c, x + 40, y, Math.abs(midX(g.hero) - x - 40) < 60 && Math.abs(g.hero.y - y) < 60, t);
    if (('DHC'.includes(m.ch) || (m.ch === 'j' && g.taken.has('valve'))) && !g.taken.has(markerId(m))) {
      const by = y - 9 + Math.sin(t * 2.5) * 2;
      halo(c, x, by, 24 + Math.sin(t * 3) * 2, 0.55);
      if (m.ch === 'D' || m.ch === 'j') {
        round(c, x - 7, by - 6, 6, 12, 2, COLOR.steel); round(c, x + 1, by - 6, 6, 12, 2, COLOR.steel);
        box(c, x - 6, by + 6, 4, 3, COLOR.rustLit); box(c, x + 2, by + 6, 4, 3, COLOR.rustLit);
      } else if (m.ch === 'C') {
        c.fillStyle = COLOR.steelDark; c.beginPath(); c.moveTo(x - 4, by - 7); c.lineTo(x + 4, by - 7); c.lineTo(x + 10, by + 7); c.lineTo(x - 10, by + 7); c.fill();
        box(c, x - 10, by + 5, 20, 2.5, COLOR.steel);
      } else {
        round(c, x - 5, by - 6, 10, 14, 2, COLOR.steel); box(c, x - 2, by - 9, 4, 3, COLOR.steel); box(c, x - 3, by - 2, 6, 8, COLOR.rustLit);
      }
    }
    if (m.ch === 'N') {
      const read = g.taken.has(markerId(m));
      round(c, x - 8, y - 34, 16, 20, 1.5, COLOR.steelDark);
      box(c, x - 6, y - 31, 12, 15, read ? '#a59f82' : '#f1e7c2');
      for (let i = 0; i < 3; i++) box(c, x - 4, y - 27 + i * 3.4, 8 - i * 2, 1.2, COLOR.rust);
      dot(c, x, y - 32, 1.4, COLOR.rust);
    }
    // 總閥打開後，後面流下來的是紅色的水
    if (m.ch === 'V' && g.done) {
      box(c, x - 13, y - 192, 26, 192, COLOR.rustDark);
      for (let i = 0; i < 9; i++) box(c, x - 11 + (i % 3) * 8, y - 192 + (t * (110 + i * 7) + i * 41) % 180, 5, 12, COLOR.rust);
    }
    if (m.ch === 'V') drawValve(c, x, y - 26, 18, g.done ? t * 0.8 : 0.4, g.done ? COLOR.edgeLit : COLOR.rust);
  }
  drawDorm(c, g, t);
  drawPlant(c, g, t);
  if (g.world.shut.has('G')) {
    for (let i = 0; i < 4; i++) box(c, r.x * VIEW_W + 3 + i * 7, r.y * VIEW_H + 12 * TILE, 4, 48, COLOR.steel);
    for (let i = 0; i < 3; i++) box(c, r.x * VIEW_W, r.y * VIEW_H + 12 * TILE + 6 + i * 16, 32, 3, COLOR.rust);
  }
}

// 住在充電站的灰貓，平常在睡，有人靠近才張開眼睛
function drawCat(c, x, y, awake, t) {
  const fur = '#8d9aa0', shade = '#66747b', breath = Math.sin(t * 1.8) * 0.5;
  line(c, [[x + 9, y - 2], [x + 14, y - 3], [x + 16, y - 7 - (awake ? Math.sin(t * 5) * 2 : 0)]], shade, 2.6);
  c.fillStyle = fur; c.beginPath(); c.ellipse(x + 1, y - 5, 10, 5.2 + breath, 0, 0, 7); c.fill();
  box(c, x - 8, y - 2.4, 18, 2.4, fur);
  for (let i = 0; i < 3; i++) line(c, [[x + 2 + i * 3, y - 9.6 + i * 0.4], [x + 2.6 + i * 3, y - 6.5]], shade, 1.2);
  const hy = y - (awake ? 10.5 : 6.5);
  c.fillStyle = fur; c.beginPath(); c.moveTo(x - 13, hy - 1); c.lineTo(x - 12.5, hy - 7.5); c.lineTo(x - 8.5, hy - 4.5); c.lineTo(x - 6.5, hy - 4.5); c.lineTo(x - 2.5, hy - 7.5); c.lineTo(x - 2, hy - 1); c.fill();
  dot(c, x - 7.5, hy, 5.4, fur);
  for (const e of [-10, -5]) awake ? dot(c, x + e, hy, 1.1, COLOR.acid) : line(c, [[x + e - 1.2, hy + 0.4], [x + e + 1.2, hy + 0.4]], COLOR.ink, 0.8);
  dot(c, x - 7.5, hy + 2, 0.7, '#e9a59a');
}

// 鐵門、拉桿、床這些宿舍才有的東西。鐵門在總閥室那邊也看得到。
function drawDorm(c, g, t) {
  const r = g.room, X = r.x * VIEW_W, Y = r.y * VIEW_H, top = Y + 12 * TILE;
  const slab = (x, w, color) => { round(c, x, top, w, 48, 2, color); box(c, x + 2, top + 8, w - 4, 2, COLOR.ink); box(c, x + 2, top + 38, w - 4, 2, COLOR.ink); };
  if (r.id === 'core') {
    if (g.world.shut.has('K')) { slab(X + 28 * TILE, 32, COLOR.steelDark); dot(c, X + 28 * TILE + 8, top + 24, 3, COLOR.rust); }
    else slab(X + 28 * TILE, 5, COLOR.steelDark);
  }
  if (r.id === 'door') {
    if (g.world.shut.has('K')) {
      slab(X, 32, COLOR.steelDark);
      // 門背面的凹痕，都在人的手邊那個高度
      for (let i = 0; i < 26; i++) { const x = X + 9 + noise(i, 1) * 21, y = top + 14 + noise(i, 2) * 17; dot(c, x, y, 1.7, '#36504e'); dot(c, x + 0.6, y + 0.7, 1, '#8fb0aa'); }
    } else slab(X + 27, 5, COLOR.steelDark);
    if (g.world.flood) {
      box(c, X + 20 * TILE, Y + 15 * TILE + 2, 96, 40, COLOR.rustDark);
      line(c, Array.from({ length: 13 }, (_, i) => [X + 20 * TILE + i * 8, Y + 15 * TILE + 3 + Math.sin(t * 3 + i) * 1.6]), COLOR.rustLit, 2);
    }
  }
  if (r.id === 'beds' && g.world.shut.has('Y')) {
    slab(X + r.w * VIEW_W - 32, 32, '#6b5746');
    dot(c, X + r.w * VIEW_W - 24, top + 24, 2.4, COLOR.steel);
  }
  if (r.id === 'tap' && g.world.shut.has('U')) {
    for (let i = 0; i < 14; i++) round(c, X + 7 * TILE + noise(i, 4) * 54, Y + 15 * TILE + 1 + noise(i, 6) * 18, 12, 9, 3, i % 3 ? COLOR.rustDark : COLOR.rust);
  }
  if (r.id === 'bottom' && g.world.shut.has('M')) for (let i = 0; i < 4; i++) box(c, X + r.w * VIEW_W - 30 + i * 8, top, 4, 48, i % 2 ? COLOR.steel : COLOR.steelDark);
  if (r.id === 'brush' && g.world.shut.has('J')) slab(X, 32, COLOR.steelDark);
  if (r.id === 'brush' && g.world.shut.has('Z')) {
    const x = X + 7 * TILE, hits = g.brush?.hits ?? 0;
    round(c, x, top, 32, 48, 3, COLOR.rustDark);
    for (let i = 0; i < 9; i++) round(c, x + (i % 3) * 10 + 1, top + Math.floor(i / 3) * 16 + 1, 10, 14, 3, noise(i, 5) > 0.5 ? COLOR.rust : '#a8431f');
    for (let i = 0; i < hits; i++) line(c, [[x + 30, top + 8 + i * 18], [x + 18, top + 16 + i * 10], [x + 22, top + 26 + i * 8], [x + 6, top + 34 + i * 4]], COLOR.glow, 1.6);
  }
  let bed = 0;
  for (const m of g.world.markers) {
    if (m.room !== r) continue;
    const x = m.tx * TILE + 8, y = (m.ty + 1) * TILE;
    if (m.ch === 'T') {
      const a = g.taken.has('lever') ? 0.8 : -0.8;
      round(c, x - 8, y - 6, 16, 6, 2, COLOR.steelDark);
      line(c, [[x, y - 5], [x + Math.sin(a) * 20, y - 5 - Math.cos(a) * 20]], COLOR.steel, 3);
      dot(c, x + Math.sin(a) * 20, y - 5 - Math.cos(a) * 20, 3.6, COLOR.danger);
    }
    if (m.ch === 'P') {
      line(c, [[x, Y], [x, y - 8], [x + 12, y - 8]], '#35617c', 9); line(c, [[x - 2, Y], [x - 2, y - 10]], '#7fb2cc', 2);
      for (const d of [70, 38, 14]) round(c, x - 7, y - d, 14, 5, 1.5, COLOR.rust);
    }
    if (m.ch === 'A' && g.taken.has('wall') && (!g.taken.has('met') || g.mode === 'tell')) drawARang(c, x - 6, y, t);
    if (m.ch === 'W' && r.id === 'door' && (g.taken.has('found') || g.pages === STORY.flee.found)) drawSeven(c, g, x, y);
    else if (m.ch === 'W' && r.id === 'door') {
      // 厚鏽、摺好的外套、拆開的燈
      for (const [dx, dy, q] of [[-14, -7, 9], [-6, -10, 11], [3, -6, 8], [-9, -20, 9], [-3, -26, 7], [-12, -15, 7]]) dot(c, x - 14 + dx, y + dy, q, dy < -14 ? '#7d3219' : COLOR.rustDark);
      for (const [dx, dy] of [[-16, -16], [-9, -30], [2, -12], [-4, -20]]) dot(c, x - 14 + dx, y + dy, 2.2, COLOR.rust);
      round(c, x + 2, y - 7, 18, 3.4, 1, '#51708a'); round(c, x + 1, y - 4, 20, 4, 1, '#3f5a72'); box(c, x + 9, y - 7, 4, 7, '#34495e');
      round(c, x + 26, y - 9, 8, 9, 3, COLOR.steelDark); round(c, x + 27.5, y - 7.5, 5, 6, 2, '#1a1518'); line(c, [[x + 37, y - 1], [x + 43, y - 1]], COLOR.steel, 1.6);
    }
    if (m.ch === 'W' && r.id === 'kitchen') {
      c.fillStyle = '#7a5a48'; c.beginPath(); c.moveTo(x - 11, y - 22); c.quadraticCurveTo(x - 17, y - 8, x - 9, y); c.lineTo(x + 9, y); c.quadraticCurveTo(x + 17, y - 8, x + 11, y - 22); c.fill();
      c.fillStyle = '#2a1c1a'; c.beginPath(); c.ellipse(x, y - 22, 11, 3.4, 0, 0, 7); c.fill();
      box(c, x + 20, y - 17, 34, 17, 'rgba(24,18,30,.8)'); round(c, x + 22, y - 20, 18, 3, 1, COLOR.steel); line(c, [[x + 39, y - 18.5], [x + 50, y - 18.5]], COLOR.ink, 2);
    }
    if (m.ch === 'R') {
      const n = bed++, done = g.taken.has(markerId(m)), neat = n === 6;
      box(c, x - 5, y - 24, 3, 24, '#7b6650'); box(c, x + 44, y - 16, 3, 16, '#7b6650'); box(c, x - 3, y - 10, 48, 4, '#8c7459');
      round(c, x - 1, y - 14, 45, 5, 2, '#b9ac94');
      round(c, x, y - 18, 11, 5, 2, '#d8cfb8');
      if (neat) round(c, x + 30, y - 19, 13, 5, 1.5, '#6f8797');
      else { c.fillStyle = '#6f8797'; c.beginPath(); c.moveTo(x + 12, y - 10); c.quadraticCurveTo(x + 18 + n, y - 24, x + 27, y - 15); c.quadraticCurveTo(x + 36, y - 20 + n, x + 42, y - 6); c.lineTo(x + 34 - n, y); c.lineTo(x + 28, y - 8); c.fill(); }
      line(c, [[x - 3.5, y - 24], [x - 3.5, y - 33]], COLOR.steelDark, 1.6);
      c.fillStyle = neat ? COLOR.rustDark : done ? COLOR.edgeLit : '#d8a640'; c.beginPath(); c.arc(x - 3.5, y - 31, 5, Math.PI, 0); c.lineTo(x + 2.5, y - 29); c.lineTo(x - 9.5, y - 29); c.fill();
      text(c, '一二三四五六七'[n], x + 22, y - 36, 9, '#cbb894', 'center', 700);
    }
  }
}

function drawRoll(c, b, g, t) {
  const y = b.y, foot = y + b.claw + 22, hot = ['chase', 'drop', 'listen'].includes(b.state), x = b.x + (b.state === 'drop' && b.t > 0 ? Math.sin(t * 70) * 1.4 : 0);
  box(c, (g.room.x * CELL_W + 2) * TILE, y - 3, (g.room.w * CELL_W - 4) * TILE, 3, COLOR.steelDark);
  // 照下來的光，找到人會變紅
  const cone = c.createLinearGradient(0, y, 0, y + 160);
  cone.addColorStop(0, hot ? 'rgba(255,122,89,.42)' : 'rgba(255,240,184,.26)'); cone.addColorStop(1, 'rgba(255,240,184,0)');
  c.fillStyle = cone; c.beginPath(); c.moveTo(x - 8, y + 18); c.lineTo(x + 8, y + 18); c.lineTo(x + 46, y + 160); c.lineTo(x - 46, y + 160); c.fill();
  line(c, [[x - 5, y + 10], [x - 5, foot - 14]], COLOR.steel, 2); line(c, [[x + 5, y + 10], [x + 5, foot - 14]], COLOR.steel, 2);
  for (const d of [-1, 1]) line(c, [[x, foot - 14], [x + d * 11, foot - 9], [x + d * 8, foot + (b.claw ? 2 : -2)]], COLOR.steel, 3);
  round(c, x - 17, y - 1, 34, 19, 5, '#8c5a3c'); round(c, x - 17, y - 1, 34, 5, 3, '#c98a55');
  dot(c, x - 11, y - 3, 3, COLOR.steel); dot(c, x + 11, y - 3, 3, COLOR.steel);
  round(c, x - 11, y + 5, 22, 10, 3, COLOR.ink);
  // 臉是點名板，一格一個人
  for (let i = 0; i < 7; i++) box(c, x - 9 + i * 2.7, y + 7.5, 1.7, 5, i < 6 && g.taken.has(markerId(beds(g)[i])) ? COLOR.edgeLit : hot ? COLOR.danger : '#6b5a3a');
}

function drawValve(c, x, y, r, a, color) {
  box(c, x - 4, y, 8, r + 8, COLOR.steelDark);
  c.strokeStyle = color; c.lineWidth = r * 0.24; c.beginPath(); c.arc(x, y, r, 0, 7); c.stroke();
  c.lineWidth = r * 0.17;
  for (let i = 0; i < 5; i++) { const b = a + i * Math.PI * 0.4; c.beginPath(); c.moveTo(x, y); c.lineTo(x + Math.cos(b) * r, y + Math.sin(b) * r); c.stroke(); }
  dot(c, x, y, r * 0.28, COLOR.steel);
}

// ---- 地形 ----

// 牆不會動，所以一個房間只畫一次存起來，鏽牆碎了才重畫
function drawTiles(view, g, cx, cy, k) {
  const r = g.room, key = [r.id, g.broken.length, k].join();
  if (view.layerKey !== key) {
    view.layerKey = key;
    view.layer = view.makeCanvas(Math.ceil(r.w * VIEW_W * k), Math.ceil(r.h * VIEW_H * k));
    const c = view.layer.getContext('2d');
    c.scale(k, k);
    c.translate(-r.x * VIEW_W, -r.y * VIEW_H);
    for (let y = r.y * CELL_H; y < (r.y + r.h) * CELL_H; y++) {
      for (let x = r.x * CELL_W; x < (r.x + r.w) * CELL_W; x++) drawTile(c, g.world, x, y, LOOKS[r.look ?? 'plant'], r.look === 'dorm');
    }
  }
  view.ctx.drawImage(view.layer, r.x * VIEW_W - cx, r.y * VIEW_H - cy, r.w * VIEW_W, r.h * VIEW_H);
}

function drawTile(c, world, tx, ty, look, wood) {
  const ch = tileAt(world, tx, ty), x = tx * TILE, y = ty * TILE, n = noise(tx, ty);
  const wall = (dx, dy) => tileAt(world, tx + dx, ty + dy) === '#';
  if (ch === '#') {
    const deep = wall(1, 0) && wall(-1, 0) && wall(0, 1) && wall(0, -1);
    box(c, x - 0.3, y - 0.3, TILE + 0.6, TILE + 0.6, deep ? look.wallDark : look.wall);
    // 磚縫
    c.globalAlpha = deep ? 0.35 : 0.8;
    box(c, x, y + 15, TILE, 1, COLOR.ink);
    box(c, x + (ty % 2 ? 4 : 12), y, 1, 15, COLOR.ink);
    c.globalAlpha = 1;
    if (n > 0.86) box(c, x + 3, y + 4, 7, 5, 'rgba(196,83,42,.28)');
    if (!wall(0, -1)) {
      box(c, x, y, TILE, 3, look.edge);
      box(c, x, y, TILE, 1, look.edgeLit);
      if (n < 0.4) box(c, x + n * 24, y + 3, 3, 3 + n * 10, look.edge);
      if (n > 0.8 && !wood) line(c, [[x + 6, y], [x + 4, y - 5]], look.edge, 1.2);
      if (n > 0.8 && !wood) line(c, [[x + 6, y], [x + 8, y - 4]], look.edgeLit, 1);
    }
    if (!wall(0, 1)) { box(c, x, y + 13, TILE, 3, COLOR.rustDark); if (n > 0.6) box(c, x + n * 9, y + 15, 2, 4 + n * 5, COLOR.rustDark); }
    if (!wall(-1, 0)) box(c, x, y, 2, TILE, look.left);
    if (!wall(1, 0)) box(c, x + 14, y, 2, TILE, '#0c2123');
  }
  if (ch === '=') {
    box(c, x, y, TILE, 4, COLOR.steelDark);
    box(c, x, y, TILE, 1.2, COLOR.steel);
    line(c, [[x + 1, y + 4], [x + 8, y + 8], [x + 15, y + 4]], COLOR.steelDark, 1.2);
    if (n > 0.6) box(c, x + 4, y + 1, 5, 3, COLOR.rust);
  }
  if (ch === 'X') {
    box(c, x - 0.3, y - 0.3, TILE + 0.6, TILE + 0.6, COLOR.rustDark);
    round(c, x + 1, y + 1, 14, 14, 2, n > 0.5 ? COLOR.rust : '#a8431f');
    box(c, x + 2, y + 2, 11, 1.5, COLOR.rustLit);
    line(c, [[x + 3 + n * 6, y + 3], [x + 8, y + 8], [x + 5 + n * 6, y + 13]], COLOR.ink, 1.3);
    dot(c, x + 3.5, y + 12.5, 1, COLOR.ink); dot(c, x + 12.5, y + 12.5, 1, COLOR.ink);
  }
}

function drawAcid(c, g, cx, t) {
  const y0 = g.room.y * CELL_H, x0 = Math.floor(cx / TILE);
  for (let ty = y0; ty < y0 + g.room.h * CELL_H; ty++) {
    for (let tx = x0; tx <= x0 + CELL_W; tx++) {
      if (tileAt(g.world, tx, ty) !== '^') continue;
      const x = tx * TILE, y = ty * TILE;
      c.fillStyle = '#5f9a2c';
      c.beginPath(); c.moveTo(x - 0.3, y + 16);
      for (let i = 0; i <= 4; i++) c.lineTo(x + i * 4.1 - 0.2, y + 4 + Math.sin(t * 2 + (x + i * 4) * 0.12) * 1.5);
      c.lineTo(x + 16.3, y + 16); c.fill();
      line(c, [0, 1, 2, 3, 4].map(i => [x + i * 4, y + 4 + Math.sin(t * 2 + (x + i * 4) * 0.12) * 1.5]), COLOR.acid, 1.6);
      const up = (t * 0.5 + noise(tx, 5)) % 1;
      dot(c, x + 8, y + 13 - up * 9, 1.4, COLOR.acid);
    }
  }
}

// 鏽蟲：照到光縮成一顆顆硬殼，暗的時候散開在牆上爬
function drawBugs(c, g, cx, t) {
  const r = g.room, x0 = Math.floor(cx / TILE);
  if (r.look !== 'vein') return;
  for (let ty = r.y * CELL_H; ty < (r.y + r.h) * CELL_H; ty++) for (let tx = x0; tx <= x0 + CELL_W; tx++) {
    if (tileAt(g.world, tx, ty) !== '%') continue;
    const x = tx * TILE, y = ty * TILE;
    if (isSolid(g.world, tx, ty)) {
      box(c, x, y, TILE, TILE, '#4a2418');
      for (let i = 0; i < 4; i++) {
        const px = x + 4 + (i % 2) * 8, py = y + 4 + (i >> 1) * 8, n = noise(tx * 4 + i, ty);
        dot(c, px, py, 4.6, n > 0.5 ? COLOR.rust : '#a8431f');
        c.strokeStyle = COLOR.rustDark; c.lineWidth = 1; c.beginPath(); c.arc(px, py, 2.6, n * 6, n * 6 + 4); c.stroke();
        dot(c, px - 1.4, py - 1.6, 1, COLOR.rustLit);
      }
    } else for (let i = 0; i < 3; i++) {
      const n = noise(tx * 3 + i, ty), a = n * 6.3 + Math.sin(t * 1.5 + n * 9), px = x + 8 + Math.cos(a) * (5 + n * 6), py = y + 8 + Math.sin(a) * (5 + n * 6);
      c.globalAlpha = 0.55;
      line(c, [[px - 2.6, py + Math.sin(t * 12 + n * 9)], [px + 2.6, py - Math.sin(t * 12 + n * 9)]], COLOR.rustDark, 1.2);
      dot(c, px, py, 1.8, '#8a4a30');
      c.globalAlpha = 1;
    }
  }
}

// 水停就長的鏽、髒水。水快停的時候，鏽會先冒出小芽
function drawTide(c, g, cx, t) {
  const r = g.room, x0 = Math.floor(cx / TILE);
  if (r.look !== 'still' && r.id !== 'bottom') return;
  const left = g.world.clean ? 99 : FLOW - g.tide % TIDE, sprout = left > 0 && left < 0.9 ? 1 - left / 0.9 : 0;
  for (let ty = r.y * CELL_H; ty < (r.y + r.h) * CELL_H; ty++) for (let tx = x0; tx <= x0 + CELL_W; tx++) {
    const ch = tileAt(g.world, tx, ty), x = tx * TILE, y = ty * TILE, n = noise(tx, ty);
    if (ch === '~') {
      const clean = g.world.clean, wave = i => y + 4 + Math.sin(t * (g.world.flow ? 5 : 1) + (x + i * 4) * 0.12) * (g.world.flow ? 1.8 : 0.5);
      c.globalAlpha = clean ? 0.6 : 1;
      c.fillStyle = clean ? '#4fa3a6' : '#6b4a1c'; c.beginPath(); c.moveTo(x - 0.3, y + 16); for (let i = 0; i <= 4; i++) c.lineTo(x + i * 4.1 - 0.2, wave(i)); c.lineTo(x + 16.3, y + 16); c.fill();
      line(c, [0, 1, 2, 3, 4].map(i => [x + i * 4, wave(i)]), clean ? '#c4f0ea' : '#c08a36', 1.6);
      c.globalAlpha = 1;
    }
    if (ch !== '&' && ch !== '*') continue;
    if (ch === '*' && !isSolid(g.world, tx, ty) && g.world.level < g.world.order[tx * 1000 + ty] - 0.7) continue;
    if (isSolid(g.world, tx, ty)) {
      box(c, x - 0.3, y - 0.3, TILE + 0.6, TILE + 0.6, '#5a2413');
      round(c, x + n * 3, y + 1, 12, 13, 5, n > 0.5 ? '#b4481f' : '#97391a');
      dot(c, x + 5 + n * 6, y + 5, 2.6, COLOR.rust); dot(c, x + 11 - n * 5, y + 11, 2, COLOR.rustLit);
    } else {
      dot(c, x + 3 + n * 10, y + 8, 1.2, 'rgba(196,83,42,.5)');
      if (sprout || ch === '*') { dot(c, x + 4 + n * 4, y + 5, 1 + (sprout || 0.8) * 4 * n, '#97391a'); dot(c, x + 12 - n * 3, y + 11, 1 + (sprout || 0.8) * 5 * (1 - n), '#b4481f'); }
    }
  }
  if (r.id === 'pump' && g.world.shut.has('I')) {
    const x = (r.x + r.w) * VIEW_W - 32, y = (r.y * CELL_H + 12) * TILE;
    for (let i = 0; i < 16; i++) dot(c, x + (i % 4) * 9 + 3, y + 6 + Math.floor(i / 4) * 12, 8, i % 3 ? COLOR.rustDark : '#97391a');
    for (let i = 0; i < 7; i++) dot(c, x + noise(i, 1) * 30, y + noise(i, 2) * 46, 2, COLOR.rust);
  }
}

// 井底：深閥、拉桿、阿讓。每開一個閘門，地上就多一條水
function drawBottom(c, g, t) {
  const X = g.room.x * VIEW_W, floor = (g.room.y * CELL_H + 15) * TILE, x = X + 30 * TILE + 8, v = g.valve, done = g.taken.has('valve');
  const open = gatesOpen(g), ways = [[X + 14 * TILE, x - 40], [x + 30, X + 46 * TILE], [X + 4 * TILE, x + 60]];
  for (let k = 0; k < (done ? 3 : open); k++) {
    const [a, b] = ways[k];
    c.globalAlpha = 0.75; box(c, a, floor - 3 - k, b - a, 3 + k, '#7fd0d6');
    for (let i = 0; i < 9; i++) box(c, a + ((i * 71 + t * 130) % (b - a - 26)), floor - 2.5 - k, 22, 1.2, '#eafcf8');
    c.globalAlpha = 1;
  }
  if (done) for (let i = 0; i < 6; i++) { const k = (t * 1.4 + i / 6) % 1; c.globalAlpha = 0.7 * (1 - k); dot(c, x + 24 + Math.sin(i * 9 + t * 3) * 8, floor - k * 120, 5 + k * 7, '#bff0ee'); c.globalAlpha = 1; }
  // 深閥
  round(c, x + 10, floor - 40, 34, 40, 5, '#4c6a70'); round(c, x + 10, floor - 40, 34, 8, 4, '#8fb7bd');
  for (const d of [15, 27, 39]) dot(c, x + d, floor - 12, 1.8, COLOR.ink);
  c.strokeStyle = COLOR.rust; c.lineWidth = 3; c.beginPath(); c.arc(x + 27, floor - 24, 8, 0, 7); c.stroke();
  const a = done ? 0.75 : v?.state === 'swap' && v.time === undefined ? -0.55 : -0.7;
  line(c, [[x + 12, floor - 34], [x + 12 + Math.sin(a) * 30, floor - 34 - Math.cos(a) * 22]], COLOR.steel, 3.4);
  dot(c, x + 12 + Math.sin(a) * 30, floor - 34 - Math.cos(a) * 22, 3.6, COLOR.danger);
  line(c, [[x + 50, floor - 44], [x + 50, floor - 36]], COLOR.steelDark, 1.6);
  if (v?.state !== 'hold') { round(c, x + 45, floor - 36, 11, 14, 1, '#e6dcb8'); box(c, x + 47, floor - 32, 7, 1, COLOR.rust); }
  // 阿讓：拉著閥往後仰、站在旁邊唸、坐在地上
  if (done && g.mode !== 'tell') return;
  if (v?.state === 'pull' || v?.state === 'look') { c.save(); c.translate(x - 22, floor); c.rotate(-0.24 + Math.sin(t * 22) * 0.012); drawARang(c, 0, 0, t, 'pull'); c.restore(); }
  else drawARang(c, x + 66, floor, t, done && g.page > 0 && g.page < 7 ? 'sit' : 'read');
}

// 二號幫浦：橫躺的大汽缸，左上角掛著那個壞掉的鐘
function drawPump(c, g, p, t) {
  const on = g.world.flow, done = g.taken.has('pump'), beat = on ? Math.sin(t * 9) : 0, foot = p.y + p.h;
  for (const j of g.jets) {
    if (j.t < 0.6) { for (let i = 0; i < 3; i++) dot(c, j.x - 5 + i * 5, foot - 3 - Math.sin(t * 20 + i) * 2, 2 + j.t * 3, 'rgba(230,240,230,.6)'); continue; }
    const k = Math.min(1, (j.t - 0.6) * 9), fade = Math.min(1, (1.1 - j.t) * 6);
    c.globalAlpha = 0.85 * fade;
    for (let i = 0; i < 7; i++) dot(c, j.x + Math.sin(t * 24 + i * 2) * 3, foot - 4 - i * 9 * k, 6 + i * 0.9, '#e6f1ea');
    c.globalAlpha = 1;
  }
  c.save();
  c.translate(p.x, p.y);
  round(c, 4, 66, 66, 8, 2, COLOR.ink);
  line(c, [[56, 30], [70, 30], [70, -90]], '#4a4a2c', 13); line(c, [[53, 27], [66, 27], [66, -90]], '#7b7a45', 3);
  round(c, 4, 20, 60, 48, 12, done ? '#4f8f83' : '#8a5a2b'); round(c, 4, 20, 60, 12, 8, done ? '#8fd0b8' : '#c98a45');
  for (const x of [16, 52]) box(c, x, 20, 4, 48, '#5b3a1c');
  // 飛輪
  c.save(); c.translate(38, 44); c.rotate(on ? t * 6 : 0.4);
  c.strokeStyle = COLOR.steel; c.lineWidth = 3.4; c.beginPath(); c.arc(0, 0, 15, 0, 7); c.stroke(); c.lineWidth = 2.4;
  for (let i = 0; i < 4; i++) line(c, [[0, 0], [Math.cos(i * 1.57) * 15, Math.sin(i * 1.57) * 15]], COLOR.steel, 2.4);
  c.restore(); dot(c, 38, 44, 4, COLOR.rust);
  round(c, 24, 4 + beat * 4, 26, 18, 3, '#6f6e3e'); box(c, 34, -2 + beat * 4, 6, 10, COLOR.steel);
  // 鐘
  if (done) { line(c, [[4, 18], [-4, 14], [-2, 24]], COLOR.steelDark, 2); }
  else {
    line(c, [[8, 22], [1, 18]], COLOR.steelDark, 4);
    dot(c, 1, 18, 11, '#3a2a18'); dot(c, 1, 18, 9, on ? COLOR.glow : '#8d8257');
    const a = g.tide / FLOW * 6.28; line(c, [[1, 18], [1 + Math.sin(a) * 6.5, 18 - Math.cos(a) * 6.5]], COLOR.danger, 1.6); line(c, [[1, 18], [1, 13]], COLOR.ink, 1.6);
    for (let i = 0; i < p.hits; i++) line(c, [[-5 + i * 6, 11], [-2 + i * 4, 17], [-6 + i * 7, 25]], COLOR.ink, 1.2);
    if (!on || p.guard) for (const [x, y, q] of [[-7, 12, 6], [2, 8, 7], [9, 14, 6], [-6, 23, 6], [4, 27, 7], [1, 18, 7]]) dot(c, x, y, q, x + y > 20 ? '#97391a' : '#b4481f');
  }
  c.restore();
}

// 大刷：一整顆滾動的鋼刷，後面拖著小車
function drawBrush(c, b, t) {
  const spin = b.state === 'stuck' || b.state === 'dazed' ? 0.4 : t * (b.state === 'charge' ? 22 : b.state === 'wind' ? 14 : 5);
  const shake = b.state === 'wind' || b.state === 'scrub' ? Math.sin(t * 50) * 0.8 : 0;
  c.save();
  c.translate(midX(b) + shake, b.y + b.h);
  c.scale(b.dir, 1);
  if (b.state === 'stuck') c.rotate(-0.12);
  round(c, -25, -24, 24, 17, 4, '#3f6f86'); round(c, -25, -24, 24, 5, 3, '#6fa6bd');
  dot(c, -19, -5, 5, COLOR.ink); dot(c, -19, -5, 2, COLOR.steel);
  line(c, [[-12, -24], [-12, -34], [-7, -34]], COLOR.steel, 2.4);
  c.fillStyle = '#c9b27a'; c.beginPath(); c.moveTo(-8, -39); c.lineTo(3, -43); c.lineTo(3, -28); c.lineTo(-8, -32); c.fill(); // 收音的喇叭
  c.translate(8, -18);
  for (let i = 0; i < 22; i++) { const a = spin + i * Math.PI / 11, q = 15 + (i % 3) * 1.6; line(c, [[Math.cos(a) * 9, Math.sin(a) * 9], [Math.cos(a + 0.12) * q, Math.sin(a + 0.12) * q]], i % 2 ? COLOR.steel : '#8fa9a4', 1.8); }
  dot(c, 0, 0, 10, COLOR.rust); dot(c, 0, 0, 6, COLOR.rustLit); dot(c, Math.cos(spin) * 3, Math.sin(spin) * 3, 1.6, COLOR.ink);
  c.restore();
}

// 阿讓：四十七歲，工作外套，手電筒，兩個便當
function drawARang(c, x, y, t, pose = 'stand') {
  const breath = Math.sin(t * 1.6) * 0.4;
  c.save(); c.translate(x, y);
  if (pose === 'read') c.scale(-1, 1);
  const beam = c.createLinearGradient(8, 0, 74, 0); beam.addColorStop(0, 'rgba(255,240,190,.5)'); beam.addColorStop(1, 'rgba(255,240,190,0)');
  if (pose === 'stand') { c.fillStyle = beam; c.beginPath(); c.moveTo(9, -17); c.lineTo(74, -34); c.lineTo(74, 0); c.lineTo(9, -14); c.fill(); }
  if (pose === 'sit') { c.translate(0, 8); line(c, [[-2, -11], [10, -12], [12, -9]], '#2b3340', 4.4); }
  else { line(c, [[-3, -11], [-3.5, -1]], '#2b3340', 4); line(c, [[3, -11], [pose === 'pull' ? 9 : 3.5, -1]], '#2b3340', 4); }
  round(c, -6.5, -25 - breath, 13, 15, 3.5, '#5d7048'); box(c, -0.6, -24 - breath, 1.2, 13, '#3f4e30'); box(c, -6.5, -17, 13, 1.6, '#e3b23c');
  if (pose === 'pull') { line(c, [[-3, -22], [17, -27]], '#5d7048', 3.6); line(c, [[4, -21], [18, -29]], '#5d7048', 3.6); }
  else { line(c, [[-5, -22 - breath], [-9, -13]], '#5d7048', 3.6); line(c, [[5, -22 - breath], [9, -16]], '#5d7048', 3.6); }
  if (pose === 'stand') { round(c, 8, -17.5, 7, 3.6, 1, COLOR.ink); round(c, -14, -13, 10, 8, 1.5, '#d9d2bf'); line(c, [[-12, -9], [-6, -9]], COLOR.danger, 1.2); }
  if (pose === 'read') { round(c, 6, -21, 10, 8, 1, '#e6dcb8'); box(c, 10.6, -21, 0.8, 8, COLOR.rust); }
  dot(c, 0, -30 - breath, 5.2, '#d9a47e'); c.fillStyle = '#4a4745'; c.beginPath(); c.arc(0, -31 - breath, 5.6, Math.PI * 0.95, Math.PI * 2.02); c.fill();
  dot(c, 2.6, -30 - breath, 0.8, COLOR.ink); line(c, [[2, -27.4 - breath], [4, -27.4 - breath]], '#9a6a50', 0.9);
  c.restore();
}

// ---- 角色 ----

function drawHero(c, h, t) {
  if (h.safeT > 0 && Math.floor(t * 18) % 2) return;
  const run = h.ground && Math.abs(h.vx) > 20, step = run ? Math.sin(h.x * 0.32) : 0;
  c.save();
  c.translate(midX(h), h.y + h.h);
  c.scale(h.face, 1);
  if (h.dashT > 0) { c.rotate(0.35); c.scale(1.2, 0.85); }
  else if (!h.ground) c.scale(0.95, 1.05);
  // 腳
  const air = h.ground ? 0 : 2;
  line(c, [[-2.5, -5], [-2.5 + step * 3.5, -1.2 - Math.max(0, -step) * 2 + air * 0.3]], COLOR.ink, 2.6);
  line(c, [[2.5, -5], [2.5 - step * 3.5, -1.2 - Math.max(0, step) * 2 - air]], COLOR.ink, 2.6);
  // 推進器
  if (h.hasDash) { round(c, -8.5, -12, 4, 7, 1.5, COLOR.steel); box(c, -8, -5.5, 3, 2, COLOR.rustLit); }
  if (h.hasBoost) { round(c, -11.5, -11, 3.6, 6, 1.5, COLOR.steel); box(c, -11, -5.5, 2.6, 2, COLOR.rustLit); }
  // 桶身
  const bob = run ? Math.abs(step) * 0.8 : Math.sin(t * 2.2) * 0.35;
  round(c, -5.5, -12.5 - bob, 11, 9.5, 3, COLOR.rust);
  round(c, -5.5, -12.5 - bob, 11, 3, 1.5, COLOR.rustLit);
  box(c, -5.5, -6.5 - bob, 11, 1.2, COLOR.rustDark);
  // 燈頭
  round(c, -6, -22.5 - bob, 12, 10.5, 4.5, COLOR.ink);
  round(c, -5, -21.5 - bob, 10, 8.5, 3.6, h.out ? '#56625c' : COLOR.glow);
  box(c, 0.6, -19 - bob, 1.6, 3.6, COLOR.ink); box(c, 3.2, -19 - bob, 1.6, 3.6, COLOR.ink);
  if (h.covered) { round(c, -7.5, -23 - bob, 15, 11, 3, COLOR.steelDark); box(c, -6, -13.6 - bob, 12, 1, COLOR.glow); }
  round(c, -7, -24 - bob, 14, 2.6, 1.2, COLOR.steelDark);
  line(c, [[-2, -24 - bob], [-2, -26.5 - bob], [2, -26.5 - bob], [2, -24 - bob]], COLOR.steelDark, 1.3);
  // 扳手
  const p = h.swing > 0 ? 1 - h.swing / HERO.attackTime : -1;
  c.translate(3, -9 - bob);
  c.rotate(p < 0 ? 2.35 : -2 + Math.min(1, p * 2.2) * 3);
  line(c, [[0, 0], [0, -12]], COLOR.steel, 2.2);
  c.strokeStyle = COLOR.steel; c.lineWidth = 2.2; c.beginPath(); c.arc(0, -14.5, 2.8, -0.9, 4.1); c.stroke();
  c.restore();
  if (p >= 0 && p < 0.7) {
    c.save();
    c.translate(midX(h) + h.face * 3, h.y + 9);
    c.scale(h.face, 1);
    c.globalAlpha = 0.85 * (1 - p / 0.7);
    c.strokeStyle = COLOR.glow; c.lineWidth = 5 * (1 - p); c.beginPath(); c.arc(0, 0, 19, -1.5, -1.5 + Math.min(1, p * 2.6) * 2.5); c.stroke();
    c.restore();
  }
}

function drawFoe(c, f, g) {
  const flash = f.hurtT > 0, x = midX(f), foot = f.y + f.h;
  const main = flash ? '#fff' : COLOR.rust, lit = flash ? '#fff' : COLOR.rustLit, t = f.t;
  c.save();
  c.translate(x, foot);
  if (f.kind === 'crawler') {
    c.scale(f.vx > 0 ? 1 : -1, 1);
    for (let i = 0; i < 3; i++) line(c, [[-4 + i * 4, -4], [-5 + i * 4.5 + Math.sin(t * 9 + i * 2) * 2, 0]], COLOR.ink, 1.8);
    c.fillStyle = main; c.beginPath(); c.arc(0, -4, 8, Math.PI, 0); c.closePath(); c.fill();
    for (let i = 0; i < 4; i++) { const a = Math.PI + 0.45 + i * 0.75; line(c, [[Math.cos(a) * 7, -4 + Math.sin(a) * 7], [Math.cos(a) * 11, -4 + Math.sin(a) * 11]], lit, 3); }
    box(c, -8, -5, 16, 2, COLOR.rustDark);
    dot(c, 7, -3.5, 2.6, flash ? '#fff' : COLOR.steel); dot(c, 8, -4, 1, COLOR.ink);
  }
  if (f.kind === 'moth') {
    const w = Math.sin(t * 22) * 0.7;
    for (const s of [-1, 1]) {
      c.save(); c.scale(s, 1); c.rotate(-0.2 + w * 0.5);
      c.fillStyle = flash ? '#fff' : '#5d4a52'; c.beginPath(); c.ellipse(7, -8, 7.5, 4.4, -0.4, 0, 7); c.fill();
      c.fillStyle = flash ? '#fff' : '#8a6a62'; c.beginPath(); c.ellipse(5.5, -3.5, 4.5, 3, 0.4, 0, 7); c.fill();
      dot(c, 8, -8, 1.8, lit); c.restore();
    }
    round(c, -2.5, -11, 5, 10, 2.5, flash ? '#fff' : COLOR.ink);
    dot(c, -1.4, -9, 1.1, COLOR.danger); dot(c, 1.4, -9, 1.1, COLOR.danger);
  }
  if (f.kind === 'turret') {
    c.scale(midX(g.hero) > x ? 1 : -1, 1);
    const swell = f.t > 1.8 ? 1 + (f.t - 1.8) * 0.4 : 1;
    round(c, -7, -4, 14, 4, 1, COLOR.steelDark);
    round(c, -5 * swell, -12, 10 * swell, 9, 3, main);
    line(c, [[0, -11], [0, -15], [6, -15], [7.5, -12.5]], flash ? '#fff' : COLOR.steel, 3.4);
    drawFoeWheel(c, -1, -17, lit);
    dot(c, 2, -8, 1.8, f.t > 1.8 ? COLOR.danger : COLOR.glow);
  }
  c.restore();
}
function drawFoeWheel(c, x, y, color) { line(c, [[x - 4, y], [x + 4, y]], color, 2); line(c, [[x, y], [x, y + 3]], color, 1.6); }

function drawBoss(c, b, t) {
  const flash = b.hurtT > 0, wind = b.state === 'wind', half = b.hp <= BOSS_HP / 2;
  const main = flash ? '#fff' : half ? '#d9481f' : COLOR.rust;
  c.save();
  c.translate(midX(b) + (wind || b.state === 'dying' ? Math.sin(t * 60) * 1.5 : 0), b.y + b.h);
  c.scale(b.face, 1);
  const squash = wind && b.last === 'slam' ? 0.82 : 1;
  c.scale(2 - squash, squash);
  for (const x of [-20, -9, 9, 20]) {
    const s = Math.abs(b.vx) > 1 && b.state === 'charge' ? Math.sin(t * 30 + x) * 4 : 0;
    line(c, [[x * 0.8, -12], [x * 1.25, -9], [x * 1.2 + s, -1]], COLOR.ink, 5);
  }
  round(c, -25, -40, 50, 31, 10, main);
  round(c, -25, -40, 50, 7, 5, flash ? '#fff' : COLOR.rustLit);
  box(c, -25, -20, 50, 3, COLOR.rustDark);
  for (let i = 0; i < 5; i++) dot(c, -20 + i * 10, -14, 1.5, COLOR.rustDark);
  round(c, 16, -31, 13, 13, 4, COLOR.steelDark);
  round(c, 25, -29, 6, 9, 2, wind && b.last === 'spit' ? COLOR.acid : COLOR.steel);
  // 額頭上的大轉輪就是臉，轉得越快越危險
  const a = b.state === 'sleep' ? 0.3 : t * (b.state === 'charge' ? 16 : wind ? 11 : 1.6);
  c.strokeStyle = flash ? '#fff' : COLOR.steel; c.lineWidth = 4; c.beginPath(); c.arc(-3, -30, 14, 0, 7); c.stroke();
  c.lineWidth = 3;
  for (let i = 0; i < 5; i++) { const q = a + i * Math.PI * 0.4; c.beginPath(); c.moveTo(-3, -30); c.lineTo(-3 + Math.cos(q) * 14, -30 + Math.sin(q) * 14); c.stroke(); }
  dot(c, -3, -30, 6, b.state === 'sleep' ? COLOR.ink : wind ? COLOR.danger : COLOR.glow);
  if (b.state !== 'sleep') dot(c, -1.5, -30, 2.4, COLOR.ink);
  c.restore();
}

function drawShot(c, s, t) {
  const x = midX(s), y = midY(s);
  if (s.kind === 'drop') { dot(c, x, y, 5, COLOR.rustDark); dot(c, x, y, 3.8, COLOR.rustLit); dot(c, x - 1, y - 1, 1.4, COLOR.glow); return; }
  c.save(); c.translate(x, s.y + s.h); c.scale(Math.sign(s.vx), 1);
  c.fillStyle = COLOR.rustLit; c.beginPath(); c.moveTo(-9, 0); c.quadraticCurveTo(-2, -4, 0, -13 - Math.sin(t * 30) * 2); c.quadraticCurveTo(7, -7, 6, 0); c.fill();
  c.fillStyle = COLOR.glow; c.beginPath(); c.moveTo(-3, 0); c.quadraticCurveTo(1, -3, 2, -8); c.quadraticCurveTo(5, -4, 4, 0); c.fill();
  c.restore();
}

function drawSparkDrop(c, d, t) {
  if (d.t < 2 && Math.floor(t * 12) % 2) return;
  const x = midX(d), y = midY(d) + Math.sin(t * 6);
  c.save(); c.globalAlpha = 0.35; dot(c, x, y, 8, COLOR.edgeLit); c.restore();
  c.fillStyle = COLOR.glow; c.beginPath(); c.moveTo(x + 1, y - 6); c.lineTo(x - 4, y + 1); c.lineTo(x, y + 1); c.lineTo(x - 1, y + 6); c.lineTo(x + 4, y - 1); c.lineTo(x, y - 1); c.closePath(); c.fill();
}

// ---- 粒子 ----

function addBits(view, g, dt) {
  const add = (n, x, y, speed, life, size, color, pull = 300, up = 0) => {
    for (let i = 0; i < n; i++) {
      const a = Math.random() * 6.28, v = speed * (0.4 + Math.random() * 0.6);
      view.bits.push({ x, y, vx: Math.cos(a) * v, vy: Math.sin(a) * v - up, t: life * (0.6 + Math.random() * 0.4), life, size, color, pull });
    }
  };
  for (const f of g.fx) {
    if (f.k === 'dust') add(5, f.x, f.y - 1, 35, 0.35, 2, '#9cc4b6', 0, 12);
    if (f.k === 'steam') add(3, f.x, f.y, 22, 0.45, 4.5, '#dcefe8', -40);
    if (f.k === 'spark') add(9, f.x, f.y, 170, 0.28, 1.8, COLOR.glow);
    if (f.k === 'burst') { add(10, f.x, f.y, 150, 0.6, 3, COLOR.rust, 420, 40); add(5, f.x, f.y, 90, 0.5, 2.2, COLOR.rustLit, 420, 40); }
    if (f.k === 'splash') add(9, f.x, f.y, 90, 0.45, 2.2, COLOR.acid, 420, 70);
    if (f.k === 'charge') add(16, f.x, f.y, 70, 0.7, 2, COLOR.glow, -80);
  }
  g.fx.length = 0;
  // 天花板滴水
  if (Math.random() < dt * 5) add(1, g.cam.x + Math.random() * VIEW_W, g.cam.y + Math.random() * 90, 1, 1.4, 1.3, '#9fd8d2', 380);
  for (const b of view.bits) { b.t -= dt; b.vy += b.pull * dt; b.x += b.vx * dt; b.y += b.vy * dt; }
  view.bits = view.bits.filter(b => b.t > 0);
}

function drawBits(c, bits) {
  for (const b of bits) { c.globalAlpha = Math.min(1, b.t / b.life * 1.6); dot(c, b.x, b.y, b.size * (0.4 + 0.6 * b.t / b.life), b.color); }
  c.globalAlpha = 1;
}

// ---- 光：先鋪一層暗，再把有燈的地方挖亮 ----

function drawLight(view, g, cx, cy) {
  const d = view.dark.getContext('2d'), t = view.t;
  d.setTransform(1, 0, 0, 1, 0, 0);
  d.globalCompositeOperation = 'source-over';
  d.clearRect(0, 0, view.dark.width, view.dark.height);
  d.fillStyle = g.room.look === 'vein' ? 'rgba(3,10,22,.72)' : g.room.look === 'deep' ? 'rgba(4,20,28,.38)' : 'rgba(4,16,20,.6)';
  d.fillRect(0, 0, view.dark.width, view.dark.height);
  d.scale(0.5, 0.5);
  d.globalCompositeOperation = 'destination-out';
  const lamp = (x, y, r, a = 1) => {
    x -= cx; y -= cy;
    if (x < -r || y < -r || x > VIEW_W + r || y > VIEW_H + r) return;
    const s = d.createRadialGradient(x, y, 0, x, y, r);
    s.addColorStop(0, `rgba(0,0,0,${a})`); s.addColorStop(0.4, `rgba(0,0,0,${a * 0.7})`); s.addColorStop(1, 'rgba(0,0,0,0)');
    d.fillStyle = s; d.fillRect(x - r, y - r, r * 2, r * 2);
  };
  const h = g.hero;
  if (g.mode !== 'dead') lamp(midX(h) + h.face * 8, h.y + 2, h.covered ? 46 : lampSize(g) + Math.sin(t * 7) * 2, h.covered ? 0.75 : 1);
  for (const m of g.world.markers) {
    if (m.room !== g.room) continue;
    const x = m.tx * TILE + 8, y = m.ty * TILE + 8;
    if (m.ch === 'L') lamp(x, y, 92 + Math.sin(t * 3 + m.tx) * 3, 0.85);
    if ('SV'.includes(m.ch)) lamp(x, y - 14, 90);
    if (m.ch === 'N' || m.ch === 'W') lamp(x, y - 14, 44, 0.8);
    if (m.ch === 'R') lamp(x, y - 22, 34, 0.55);
    if (m.ch === 'T' || m.ch === 'P') lamp(x, y - 8, 50, 0.8);
    if (m.ch === 'q') lamp(x, y, 130);
    if (m.ch === 'y') lamp(x, y - 10, 60, 0.8);
    if (m.ch === 'A') lamp(x, y - 8, g.taken.has('wall') ? 80 : 30, 0.8);
    if ('DHC'.includes(m.ch) && !g.taken.has(markerId(m))) lamp(x, y, 64);
  }
  for (const f of g.foes) lamp(midX(f), midY(f), 36, 0.6);
  for (const s of g.shots) lamp(midX(s), midY(s), 36, 0.8);
  for (const s of g.drops) lamp(midX(s), midY(s), 36, 0.8);
  if (g.boss) lamp(midX(g.boss), midY(g.boss), 130);
  if (g.room.id === 'bottom') lamp((g.room.x * CELL_W + 31) * TILE, (g.room.y * CELL_H + 12) * TILE, 120, 0.8);
  if (g.pump) { lamp(midX(g.pump), midY(g.pump), 110, 0.9); if (g.world.flow) lamp(g.pump.x, g.pump.y + 18, 46); }
  if (g.brush) lamp(midX(g.brush), midY(g.brush), 80, 0.8);
  if (g.roll) { lamp(g.roll.x, g.roll.y + 10, 70); lamp(g.roll.x, g.roll.y + 90, 90, 0.7); }
  const c = view.ctx;
  c.drawImage(view.dark, 0, 0, VIEW_W, VIEW_H);
  // 燈火的暖色
  c.globalCompositeOperation = 'lighter';
  if (g.mode !== 'dead' && !h.covered && !dark(g)) halo(c, midX(h) - cx, h.y + 3 - cy, 95, 0.2);
  for (const m of g.world.markers) if (m.ch === 'L' && m.room === g.room) halo(c, m.tx * TILE + 8 - cx, m.ty * TILE + 8 - cy, 58, 0.24);
  c.globalCompositeOperation = 'source-over';
}

// 聽到有人敲回來，燈會亮很多；阿讓問完那句話，又暗了一格
const dark = g => (g.hero.out && !(g.pages === STORY.flee.found && g.page > 2)) || g.day?.state === 'dark' || (g.day?.state === 'hang' && g.hero.covered);
const lampSize = g => dark(g) ? 30 : g.day ? 190 : g.flee ? 150 * g.power : g.mode === 'tell' && g.pages === STORY.meet ? (g.page < 6 ? 190 : 125) : g.taken.has('met') ? 125 : g.taken.has('knock') ? 190 : 150;

function halo(c, x, y, r, a) {
  const s = c.createRadialGradient(x, y, 0, x, y, r);
  s.addColorStop(0, `rgba(255,196,110,${a})`); s.addColorStop(1, 'rgba(255,196,110,0)');
  c.fillStyle = s; c.fillRect(x - r, y - r, r * 2, r * 2);
}

// ---- 介面 ----

function drawHud(c, g, t) {
  const h = g.hero;
  for (let i = 0; i < h.maxHp; i++) {
    const x = 12 + i * 14, on = i < h.hp, low = h.hp === 1 && Math.sin(t * 9) > 0;
    round(c, x, 12, 11, 15, 2.5, COLOR.ink);
    box(c, x + 3.5, 9.5, 4, 3, COLOR.ink);
    round(c, x + 2, 14, 7, 11, 1.5, on ? (low ? COLOR.danger : COLOR.glow) : '#1d4040');
  }
  if (g.near && g.mode === 'play') {
    const x = midX(h) - g.cam.x, y = h.y - g.cam.y - 38;
    label(c, g.near.includes('　') ? g.near : '↑ ' + g.near, x, y, 11); // 有寫按鍵的就不用再加 ↑
  }
  if (g.msg && g.mode === 'play') label(c, g.msg.text, VIEW_W / 2, 58, 13, Math.min(1, g.msg.t * 2));
  if (NIGHT[g.day?.n] && g.mode === 'play') drawNight(c, g, t);
  const b = g.boss;
  if (b && b.state !== 'sleep' && b.state !== 'dying') {
    round(c, 110, 250, 260, 9, 3, COLOR.ink);
    round(c, 112, 252, 256 * Math.max(0, b.hp / BOSS_HP), 5, 2, COLOR.rustLit);
  }
  if (g.mode === 'play') drawMapCells(c, g, VIEW_W - 12 - MAP_W * 8, 10, 8, 5, false);
}

function label(c, s, x, y, size, a = 1) {
  c.font = `500 ${size}px ${FONT}`;
  const w = c.measureText(s).width + 18;
  x = Math.max(w / 2 + 6, Math.min(VIEW_W - w / 2 - 6, x));
  c.globalAlpha = a * 0.88;
  round(c, x - w / 2, y - size * 0.95, w, size * 1.9, 5, COLOR.ink);
  c.globalAlpha = a;
  text(c, s, x, y, size, COLOR.text, 'center');
  c.globalAlpha = 1;
}

function drawMapCells(c, g, x0, y0, w, h, big) {
  const cell = (x, y) => g.seen.has(x + ',' + y);
  for (const r of ROOMS) {
    for (let y = r.y; y < r.y + r.h; y++) for (let x = r.x; x < r.x + r.w; x++) {
      if (!cell(x, y)) continue;
      const px = x0 + x * w, py = y0 + y * h, here = Math.floor(midX(g.hero) / VIEW_W) === x && Math.floor(midY(g.hero) / VIEW_H) === y;
      box(c, px, py, w, h, here && !big ? COLOR.glow : g.world.markers.some(m => m.room === r && m.ch === 'S') ? '#3f8a7c' : r.look === 'dorm' ? '#5a4860' : r.look === 'vein' ? '#23507a' : r.look === 'still' ? '#5c5a2c' : r.look === 'deep' ? '#4f8a94' : '#28595a');
      // 有開口的那一邊不畫線
      const side = (dx, dy, x1, y1, x2, y2) => {
        const same = x + dx >= r.x && x + dx < r.x + r.w && y + dy >= r.y && y + dy < r.y + r.h;
        if (same) return;
        let gap = false;
        for (let i = 0; i < (dx ? CELL_H : CELL_W); i++) {
          const tx = dx ? (x + (dx > 0 ? 1 : 0)) * CELL_W - (dx > 0 ? 1 : 0) : x * CELL_W + i, ty = dy ? (y + (dy > 0 ? 1 : 0)) * CELL_H - (dy > 0 ? 1 : 0) : y * CELL_H + i;
          if (y + dy >= 0 && tileAt(g.world, tx, ty) !== '#') gap = true;
        }
        line(c, [[x1, y1], [x2, y2]], COLOR.text, big ? 1.6 : 0.8);
        if (gap) line(c, [[x1 + (x2 - x1) * 0.35, y1 + (y2 - y1) * 0.35], [x1 + (x2 - x1) * 0.65, y1 + (y2 - y1) * 0.65]], big ? COLOR.rustLit : '#28595a', big ? 3 : 1.4);
      };
      side(-1, 0, px, py, px, py + h); side(1, 0, px + w, py, px + w, py + h);
      side(0, -1, px, py, px + w, py); side(0, 1, px, py + h, px + w, py + h);
    }
  }
}

function drawMap(c, g, t) {
  c.globalAlpha = 0.93; box(c, 0, 0, VIEW_W, VIEW_H, COLOR.ink); c.globalAlpha = 1;
  const w = 44, h = 24, x0 = (VIEW_W - MAP_W * w) / 2, y0 = 46;
  text(c, '地圖', x0, 28, 18, COLOR.text, 'left', 700);
  text(c, `走過 ${g.seen.size} / ${cellCount()} 格`, x0 + MAP_W * w, 29, 12, COLOR.soft, 'right');
  drawMapCells(c, g, x0, y0, w, h, true);
  const at = (tx, ty) => [x0 + tx / CELL_W * w, y0 + ty / CELL_H * h];
  const seen = (tx, ty) => g.seen.has(Math.floor(tx / CELL_W) + ',' + Math.floor(ty / CELL_H));
  for (let ty = 0; ty < g.world.lines; ty++) for (let tx = 0; tx < g.world.cols; tx++) {
    if (tileAt(g.world, tx, ty) === 'X' && seen(tx, ty)) { const [x, y] = at(tx, ty); box(c, x, y, 2.4, 3, COLOR.rustLit); }
  }
  for (const r of ROOMS) {
    // 只寫走過的房間
    if (![...g.seen].some(s => { const [a, b] = s.split(',').map(Number); return a >= r.x && a < r.x + r.w && b >= r.y && b < r.y + r.h; })) continue;
    text(c, r.name, x0 + (r.x + r.w / 2) * w, y0 + r.y * h + 8, r.w * w < r.name.length * 11 ? 7.5 : 9, COLOR.text, 'center');
  }
  for (const m of g.world.markers) {
    if (!seen(m.tx, m.ty)) continue;
    // 太高的往下移一點，才不會蓋到房間名字
    const [x, row] = at(m.tx, m.ty), y = Math.max(row, y0 + m.room.y * h + 16);
    if (m.ch === 'S') { round(c, x - 4, y - 5, 8, 10, 2, COLOR.glow); box(c, x - 1.5, y - 7, 3, 2, COLOR.glow); }
    if ('DHNC'.includes(m.ch) && !g.taken.has(markerId(m))) dot(c, x, y, 3, COLOR.acid);
  }
  const [hx, hy] = at(midX(g.hero) / TILE, midY(g.hero) / TILE);
  c.strokeStyle = COLOR.glow; c.lineWidth = 1.4; c.beginPath(); c.arc(hx, hy, 6 + Math.sin(t * 5) * 1.5, 0, 7); c.stroke();
  dot(c, hx, hy, 3, COLOR.danger);
  let x = x0;
  for (const [mark, s] of [['me', '你在這裡'], ['save', '充電站'], ['rust', '鏽牆'], ['item', '還沒找到的東西']]) {
    if (mark === 'me') dot(c, x + 4, 228, 3, COLOR.danger);
    if (mark === 'save') round(c, x + 1, 223, 7, 10, 2, COLOR.glow);
    if (mark === 'rust') box(c, x + 1, 225, 7, 7, COLOR.rustLit);
    if (mark === 'item') dot(c, x + 4, 228, 3, COLOR.acid);
    text(c, s, x + 13, 229, 11, COLOR.soft);
    x += 34 + s.length * 11;
  }
  text(c, 'M 關閉', x0 + MAP_W * w, 229, 11, COLOR.soft, 'right');
}

const MAP_W = Math.max(...ROOMS.map(r => r.x + r.w));
const cellCount = () => ROOMS.reduce((n, r) => n + r.w * r.h, 0);

function drawPanel(c, title, lines) {
  const h = 62 + lines.length * 20;
  c.globalAlpha = 0.6; box(c, 0, 0, VIEW_W, VIEW_H, COLOR.ink); c.globalAlpha = 1;
  round(c, 70, (VIEW_H - h) / 2, 340, h, 10, '#143436');
  text(c, title, VIEW_W / 2, (VIEW_H - h) / 2 + 26, 18, COLOR.text, 'center', 700);
  lines.forEach((s, i) => text(c, s, VIEW_W / 2, (VIEW_H - h) / 2 + 56 + i * 20, 12, COLOR.soft, 'center'));
}

function drawGot(c, g) {
  if (g.got === 'D') drawPanel(c, '蒸汽推進器', ['按 C 往前衝，跳在空中也可以。', '衝刺時不會受傷，還能撞開鏽牆。', '空白鍵繼續']);
  else if (g.got === 'j') drawPanel(c, '兩組推進器', ['阿沉背走的那組，早就沒電了，綁上來還能用。', '按住 ↑ 再按 C，往上噴。落地才能再噴一次。', '空白鍵繼續']);
  else if (g.got === 'C') drawPanel(c, '遮光罩', ['按住 V 把燈遮住，放開就亮。', '遮著走比較慢，可是追光的東西找不到你。', '空白鍵繼續']);
  else drawPanel(c, '備用電瓶', ['電量上限多一格。', '空白鍵繼續']);
}

// 拉著拉桿的時候：上面是阿讓唸的那一頁，鏽從畫面四邊慢慢長進來
function drawHold(c, g) {
  const v = g.valve, lines = STORY.valve.book[v.page], grow = 6 + v.page * 16 + Math.min(60, v.time * (v.page === 2 ? 4.5 : 1.7));
  for (let i = 0; i < 150; i++) {
    const n = noise(i, 71), m = noise(i, 73), side = i % 4, d = grow * (0.35 + m * 0.75), q = 5 + n * 8;
    const along = (Math.floor(i / 4) + n) / 38, x = side < 2 ? along * VIEW_W : side === 2 ? d - q : VIEW_W - d + q, y = side > 1 ? along * VIEW_H : side === 0 ? d * 0.7 - q : VIEW_H - d * 0.7 + q;
    dot(c, x, y, q + 2, COLOR.rustDark); dot(c, x, y, q, n > 0.5 ? '#97391a' : '#b4481f');
  }
  const h = 28 + lines.length * 20, y = 52;
  round(c, 90, y, 300, h, 3, '#e6dcb8'); box(c, 104, y, 1, h, COLOR.rust);
  lines.forEach((s, i) => text(c, s, 116, y + 24 + i * 20, 13, '#2b2a22'));
}

function drawTell(c, g, t) {
  const lines = g.pages[g.page], card = g.scene === 'card';
  if (card) {
    const h = 58 + lines.length * 21, y = (VIEW_H - h) / 2;
    c.globalAlpha = 0.6; box(c, 0, 0, VIEW_W, VIEW_H, COLOR.ink); c.globalAlpha = 1;
    round(c, 78, y, 324, h, 4, '#e6dcb8');
    box(c, 78, y + 26, 324, 1, COLOR.rust);
    dot(c, 240, y + 7, 3, COLOR.ink);
    text(c, '巡檢卡', 94, y + 15, 12, COLOR.rust, 'left', 700);
    lines.forEach((s, i) => text(c, s, 94, y + 45 + i * 21, 13, '#2b2a22'));
    text(c, '空白鍵', 388, y + h - 13, 10, '#77704f', 'right');
    return;
  }
  if (g.scene === 'talk') {
    const h = 34 + lines.length * 21, y = 40; // 放上面，才不會擋到講話的人
    c.globalAlpha = 0.92; round(c, 60, y, 360, h, 8, COLOR.ink); c.globalAlpha = 1;
    lines.forEach((s, i) => text(c, s, 80, y + 21 + i * 21, 13.5, COLOR.text));
    text(c, '空白鍵', 406, y + h - 11, 10, COLOR.soft, 'right');
    return;
  }
  box(c, 0, 0, VIEW_W, VIEW_H, COLOR.ink);
  if (g.scene === 'descent') {
    // 走廊上替七號留的那盞燈
    halo(c, 240, 84, 110, 0.45);
    line(c, [[240, 0], [240, 68]], COLOR.steelDark, 2); round(c, 226, 68, 28, 6, 2, COLOR.steelDark); round(c, 230, 74, 20, 20, 8, COLOR.glow);
    text(c, '七', 240, 120, 16, '#cbb894', 'center', 700);
  } else if (g.scene === 'day') drawDay(c, g, t);
  else if (g.scene === 'shut' || g.scene === 'out') drawLast(c, g, t);
  else if (g.scene === 'rise') {
    // 井筒底下，水往上漲
    const y = 120 - g.page * 22 - Math.min(16, g.modeT * 5);
    box(c, 184, 0, 112, 136, '#1a2f38'); box(c, 184, y, 112, 136 - y, g.page ? '#5a4a2a' : '#4f8a94');
    line(c, Array.from({ length: 15 }, (_, i) => [184 + i * 8, y + Math.sin(t * 3 + i) * 2]), g.page ? '#c08a36' : '#c4f0ea', 2);
    box(c, 176, 0, 8, 136, '#466873'); box(c, 296, 0, 8, 136, '#466873');
    halo(c, 240, 26, 60, 0.5); dot(c, 240, 26, 6, COLOR.glow);
  } else if (g.scene === 'spill') {
    // 掛在牆上的工作紀錄，一格停一格鏽
    round(c, 176, 24, 128, 108, 4, '#e6dcb8'); dot(c, 240, 32, 3, COLOR.ink);
    for (let i = 0; i < 24; i++) { const x = 190 + (i % 6) * 18, y = 46 + Math.floor(i / 6) * 20; round(c, x, y, 13, 14, 2, i % 2 ? COLOR.rust : '#7f8a80'); }
  } else if (g.scene === 'intro') {
    const last = g.page === g.pages.length - 1;
    halo(c, 240, 96, 120, 0.5);
    if (last) { c.save(); c.translate(240, 132); c.scale(2.6, 2.6); c.translate(-5, -18); drawHero(c, { ...newHero(0, 0), ground: true }, t); c.restore(); }
    else {
      c.save(); c.translate(240, 0); c.rotate(Math.sin(t * 1.3) * 0.05); c.scale(2.6, 2.6);
      line(c, [[0, 0], [0, 26]], COLOR.steelDark, 1);
      round(c, -7, 26, 14, 2.6, 1.2, COLOR.steelDark); round(c, -6, 28, 12, 12, 4.5, COLOR.steelDark); round(c, -5, 29, 10, 10, 3.6, COLOR.glow);
      c.restore();
    }
  } else {
    // 第二頁開始，水變成紅的
    const red = g.page > 0;
    for (let i = 0; i < 9; i++) {
      const x = 150 + i * 20 + noise(i, 2) * 8, w = 5 + noise(i, 4) * 9;
      box(c, x, 0, w, 128, red ? COLOR.rustDark : '#2c6a68');
      for (let k = 0; k < 4; k++) box(c, x + 1, ((t * (90 + i * 9) + k * 34 + i * 17) % 126) - 12, w - 3, 12, red ? COLOR.rust : COLOR.edgeLit);
    }
    box(c, 130, 126, 220, 3, red ? COLOR.rustLit : COLOR.edgeLit);
  }
  c.globalAlpha = Math.min(1, g.modeT * 2.5);
  lines.forEach((s, i) => text(c, s, VIEW_W / 2, 168 + i * 24, 15, COLOR.text, 'center'));
  c.globalAlpha = 1;
  text(c, '空白鍵', VIEW_W - 24, VIEW_H - 18, 11, COLOR.soft, 'right');
}

function drawEnd(c, g) {
  c.globalAlpha = Math.min(0.9, g.modeT); box(c, 0, 0, VIEW_W, VIEW_H, COLOR.ink); c.globalAlpha = 1;
  const m = Math.floor(g.time / 60), s = String(Math.floor(g.time % 60)).padStart(2, '0');
  const got = ch => g.world.markers.filter(k => k.ch === ch && g.taken.has(markerId(k))).length + ' / ' + g.world.markers.filter(k => k.ch === ch).length;
  text(c, ['第一段　水廠', '第二段　宿舍', '第三段　水脈', '第四段　死水段', '第五段　井底', g.ending === 'shut' ? '關上' : '撐過去'][g.act - 1], VIEW_W / 2, 92, 24, COLOR.text, 'center', 700);
  [['時間', `${m}:${s}`], ['地圖', `${g.seen.size} / ${cellCount()}`], ['備用電瓶', got('H')], ['巡檢卡', got('N')], ['倒下', `${g.deaths} 次`]].forEach(([k, v], i) => {
    const x = 80 + i * 80;
    text(c, k, x, 156, 11, COLOR.soft, 'center');
    text(c, v, x, 176, 16, COLOR.glow, 'center', 700);
  });
  text(c, g.act < 6 ? '空白鍵　繼續往下' : g.ending === 'shut' ? '空白鍵　回到關上總閥之前' : '《鏽井》到這裡結束。空白鍵可以繼續逛。', VIEW_W / 2, 222, 12, COLOR.text, 'center');
}

// ---- 第六段 ----

// 逃水時漲上來的髒水。只畫在沒有牆的格子裡
function drawFlood(c, g, cx, t) {
  const y1 = (g.room.y + g.room.h) * CELL_H, x0 = Math.floor(cx / TILE), top = g.flee.y;
  for (let ty = Math.floor(top / TILE); ty < y1; ty++) for (let tx = x0; tx <= x0 + CELL_W; tx++) {
    if (isSolid(g.world, tx, ty) || roomAt(tx * TILE, ty * TILE) !== g.room) continue;
    const y = Math.max(top, ty * TILE);
    c.globalAlpha = 0.72; box(c, tx * TILE, y, TILE + 0.4, (ty + 1) * TILE - y + 0.4, '#6a3a1e'); c.globalAlpha = 1;
    if (y === top) line(c, [0, 1, 2, 3, 4].map(i => [tx * TILE + i * 4, top + Math.sin(t * 4 + (tx * 4 + i) * 0.7) * 1.4]), COLOR.rustLit, 2);
  }
}

// 站著的人。只有顏色不一樣
function drawPerson(c, x, y, coat, hair, face = 1, hold = '') {
  c.save(); c.translate(x, y); c.scale(face, 1);
  line(c, [[-2.6, -10], [-3, -1]], '#2a2f38', 3.6); line(c, [[2.6, -10], [3, -1]], '#2a2f38', 3.6);
  round(c, -6, -25, 12, 16, 3.5, coat);
  line(c, [[-4.5, -22], [-7.5, -13]], coat, 3.4); line(c, [[4.5, -22], [hold ? 10 : 7.5, hold ? -18 : -13]], coat, 3.4);
  dot(c, 0, -30, 4.8, '#d9a47e'); c.fillStyle = hair; c.beginPath(); c.arc(0, -31, 5.3, Math.PI * 0.9, Math.PI * 2.05); c.fill();
  dot(c, 2.5, -30, 0.8, COLOR.ink);
  if (hold === 'wrench') { line(c, [[10, -14], [10, -30]], COLOR.steel, 2.2); c.strokeStyle = COLOR.steel; c.lineWidth = 2; c.beginPath(); c.arc(10, -32, 2.8, -0.9, 4.1); c.stroke(); }
  if (hold === 'lamp') { line(c, [[10, -18], [10, -12]], COLOR.steelDark, 1.2); round(c, 6, -12, 8, 8, 3, COLOR.glow); }
  c.restore();
}

function drawBottle(c, x, y, water) {
  round(c, x - 3.5, y - 12, 7, 12, 1.5, 'rgba(226,245,242,.45)'); box(c, x - 1.8, y - 15, 3.6, 3, COLOR.steel);
  if (water) round(c, x - 2.6, y - 9.5, 5.2, 8.5, 1, water);
}

// 流十天的時候，總閥室和鐵門間裡的人
function drawTown(c, g, t) {
  const X = g.room.x * VIEW_W, floor = (g.room.y * CELL_H + 15) * TILE, d = g.day?.n;
  if (g.pages === STORY.flee.found && g.room.id === 'door' && g.page > 2) return drawARang(c, X + 60, floor, t, 'read');
  if (g.room.id !== 'core' || d > 10) return;
  drawARang(c, X + 22.3 * TILE, floor, t, 'read');
  if (d === 3) {
    const left = g.pages === STORY.speak ? g.page : 0;
    for (let i = 0; i < 9; i++) if (i < 9 - left * 2) drawPerson(c, X + 38 + i * 15, floor, ['#6b5746', '#51708a', '#7a5a48', '#4c6a70', '#6f6a4a'][i % 5], ['#2a2320', '#6d6a66', '#3a2c22'][i % 3]);
    if (left < 2) drawPerson(c, X + 14.4 * TILE, floor, '#8a4b36', '#1f1a18', 1, 'wrench');
  }
  if ((d === 3 && g.pages === STORY.speak && g.page > 1) || d === 10) drawPerson(c, X + 16.4 * TILE, floor, '#7d5f86', '#d5d2cc', 1);
  // 欄杆和秀蘭的瓶子
  const rail = X + 17.6 * TILE;
  line(c, [[rail, floor - 18], [rail + 62, floor - 18]], COLOR.steelDark, 2.4); for (const x of [2, 60]) line(c, [[rail + x, floor - 18], [rail + x, floor]], COLOR.steelDark, 2);
  if ((d === 3 && g.pages === STORY.speak && g.page > 2) || d > 3) for (let i = 0; i < 4; i++) drawBottle(c, rail + 11 + i * 13, floor - 19, i < 3 ? '#9a3b1c' : d === 10 ? '#8fd6e0' : '');
}

// 靠著牆的阿沉。第三天下午，鎮上的人把他抬上去
function drawSeven(c, g, x, y) {
  const page = g.pages === STORY.flee.found ? g.page : 9;
  if ((g.day?.n ?? 0) > 3) { round(c, x - 22, y - 7, 13, 7, 2, '#d8a640'); return; }
  round(c, x - 26, y - 25, 13, 24, 5, '#33434f'); line(c, [[x - 18, y - 5], [x - 5, y - 9], [x + 1, y - 2]], '#2a3640', 5.5);
  dot(c, x - 18, y - 29, 5, '#2a3640');
  c.fillStyle = '#d8a640'; c.beginPath(); c.arc(x - 18, y - 30, 6.6, Math.PI, 0); c.lineTo(x - 9, y - 28.6); c.lineTo(x - 26, y - 28.6); c.fill();
  text(c, '七', x - 18, y - 32.5, 5.5, COLOR.ink, 'center', 900);
  round(c, x + 6, y - 9, 8, 9, 3, COLOR.steelDark); round(c, x + 7.5, y - 7.5, 5, 6, 2, '#1a1518');
  if (page > 3) { c.fillStyle = '#51708a'; c.beginPath(); c.moveTo(x - 27, y - 23); c.quadraticCurveTo(x - 14, y - 27, x - 9, y - 14); c.lineTo(x + 3, y - 8); c.lineTo(x + 5, y); c.lineTo(x - 27, y); c.fill(); round(c, x + 18, y - 6, 13, 6, 1.5, '#d9d2bf'); box(c, x + 18, y - 4, 13, 1, COLOR.danger); }
}

// 抽水機、井口的鉤子、替七號留的燈
function drawPlant(c, g, t) {
  const night = NIGHT[g.day?.n];
  let i = 0;
  for (const m of g.world.markers) {
    const n = m.ch === 'y' ? i++ : 0, x = m.tx * TILE + 8, y = (m.ty + 1) * TILE;
    if (m.room !== g.room) continue;
    if (m.ch === 'y') {
      const stop = night ? g.day.pumps[n].stop : g.day ? 0 : -1, a = stop === 0 ? t * 5 : 0.5;
      for (let k = 0; k < Math.min(12, stop * 1.2); k++) dot(c, x + (noise(k, 3) - 0.5) * (40 + stop * 3), y - noise(k, 4) * (6 + stop), 3 + noise(k, 5) * 4, k % 2 ? COLOR.rust : COLOR.rustDark);
      round(c, x - 17, y - 24, 34, 24, 4, stop < 0 ? '#3d5250' : '#4f7a74'); round(c, x - 17, y - 24, 34, 5, 3, stop < 0 ? COLOR.rustDark : COLOR.edgeLit);
      dot(c, x - 4, y - 10, 8, COLOR.ink);
      for (let s = 0; s < 3; s++) { const b = a + s * Math.PI / 3; line(c, [[x - 4 - Math.cos(b) * 6, y - 10 - Math.sin(b) * 6], [x - 4 + Math.cos(b) * 6, y - 10 + Math.sin(b) * 6]], COLOR.steel, 1.8); }
      dot(c, x + 10, y - 11, 2.6, stop > 0 ? (Math.sin(t * 10) > 0 ? COLOR.danger : COLOR.rustDark) : stop < 0 ? COLOR.ink : COLOR.acid);
      line(c, [[x + 10, y - 24], [x + 10, y - 34], [x + 22, y - 34]], COLOR.steelDark, 4);
    }
    if (m.ch === 'h') {
      const top = g.room.y * VIEW_H, hook = (m.ty - 5) * TILE - 9;
      line(c, [[x, top], [x, hook]], COLOR.steelDark, 1.6);
      c.strokeStyle = COLOR.steel; c.lineWidth = 2; c.beginPath(); c.arc(x, hook + 3.4, 3.4, -Math.PI / 2, Math.PI * 0.8); c.stroke();
    }
    if (m.ch === 'q') {
      line(c, [[x, y - 74], [x, y - 14]], COLOR.steelDark, 1.4); round(c, x - 7, y - 15, 14, 3, 1, COLOR.steelDark); round(c, x - 5, y - 12, 10, 10, 4, COLOR.glow);
      text(c, '七', x, y + 5, 8, '#cbb894', 'center', 700); halo(c, x, y - 7, 60, 0.35);
    }
  }
}

// 夜班的長條：三台抽水機在哪裡、哪一台停了、你在哪裡、離天亮多久
function drawNight(c, g, t) {
  const d = g.day, x0 = 196, w = 148, first = ROOMS.find(r => r.id === 'hall').x * CELL_W, last = (ROOMS.find(r => r.id === 'core').x + 1) * CELL_W;
  const at = tx => x0 + Math.max(0, Math.min(1, (tx - first) / (last - first))) * w;
  round(c, x0 - 10, 8, w + 20, 27, 5, 'rgba(10,26,28,.88)');
  box(c, x0, 18, w, 1.4, COLOR.steelDark);
  machines(g).forEach((m, i) => { const stop = d.pumps[i].stop, r = stop ? 4.4 + Math.sin(t * 10) : 3.4; dot(c, at(m.tx), 18.6, r, stop ? COLOR.danger : COLOR.edgeLit); if (stop) box(c, at(m.tx) - 7, 25, 14 * (1 - stop / PATIENCE), 1.6, COLOR.danger); });
  round(c, at(midX(g.hero) / TILE) - 2, 12, 4, 6, 1.5, COLOR.glow);
  box(c, x0, 30, w, 2, '#1d4040'); box(c, x0, 30, w * Math.min(1, d.t / NIGHT[d.n].long), 2, COLOR.glow);
}

// 換日子的畫面：一瓶水，一天比一天清。第十天後面是那張報失單
function drawDay(c, g, t) {
  const n = g.day.n, paper = n === 10 && g.page > 0;
  if (paper) {
    round(c, 170, 22, 140, 112, 2, '#e6dcb8'); text(c, '報失單', 240, 40, 13, '#2b2a22', 'center', 700); box(c, 184, 52, 112, 1, COLOR.rust);
    text(c, '短少：六號燈一盞。', 240, 74, 11, '#2b2a22', 'center');
    if (g.page > 1) { line(c, [[188, 75], [292, 73]], COLOR.rust, 1.8); text(c, '阿沉，一人。', 240, 104, 14, '#1f4b5a', 'center', 700); }
    return;
  }
  const color = { 1: '#8c2f16', 7: '#b98a4e', 10: '#8fd6e0' }[n];
  halo(c, 240, 86, 110, 0.4);
  box(c, 130, 128, 220, 3, COLOR.steelDark); box(c, 232, 34, 16, 12, COLOR.steel); round(c, 220, 44, 40, 84, 8, 'rgba(226,245,242,.3)');
  c.save(); c.beginPath(); c.roundRect(223, 60, 34, 65, 6); c.clip(); box(c, 223, 60, 34, 65, color);
  for (let i = 0; i < (n === 1 ? 16 : n === 7 ? 6 : 0); i++) dot(c, 226 + noise(i, 1) * 28, 64 + (noise(i, 2) * 60 + t * 6) % 60, 1.6, COLOR.rustDark);
  c.restore();
}

// 兩個結局的圖
function drawLast(c, g, t) {
  const p = g.page, lit = g.scene === 'shut';
  if (lit && p === 0) return drawValve(c, 240, 78, 40, 0.4, COLOR.rust);
  if (lit && p === 1) { round(c, 184, 26, 112, 100, 2, '#e6dcb8'); text(c, '告示', 240, 48, 15, '#2b2a22', 'center', 700); text(c, '機器故障。', 240, 82, 14, COLOR.rust, 'center', 700); return dot(c, 240, 32, 2.4, COLOR.ink); }
  if (lit && p === 3) {
    line(c, [[120, 40], [240, 40], [240, 128], [360, 128]], COLOR.steelDark, 12); line(c, [[120, 37], [236, 37]], COLOR.steel, 2);
    const k = (t * 0.7) % 1; c.globalAlpha = 1 - k; c.strokeStyle = COLOR.glow; c.lineWidth = 2; c.beginPath(); c.arc(240, 84, 12 + k * 40, 0, 7); c.stroke(); c.globalAlpha = 1;
    return;
  }
  if (!lit && p === 2) {
    // 沿著井壁的鐵梯走下去
    box(c, 130, 0, 12, 140, '#2d615c'); box(c, 338, 0, 12, 140, '#2d615c');
    for (let i = 0; i < 7; i++) box(c, 142 + i * 28, 62 + i * 11, 30, 4, COLOR.steelDark);
    halo(c, 262, 92, 90, 0.6); drawPerson(c, 246, 106, '#8a4b36', '#1f1a18', 1, 'lamp'); drawCat(c, 206, 86, true, t);
    return;
  }
  // 井口的鉤子
  if (lit) halo(c, 240, 82, 110, 0.5);
  line(c, [[240, 0], [240, 58]], COLOR.steelDark, 2);
  c.save(); c.translate(240, 106); c.scale(2, 2); c.translate(-5, -18);
  drawHero(c, { ...newHero(0, 0), ground: true, out: !lit, hasDash: true, hasBoost: true }, t);
  c.restore();
  if (!lit && p === 1) { c.save(); c.translate(196, 134); c.scale(2, 2); drawPerson(c, 0, 0, '#8a4b36', '#1f1a18', 1, 'wrench'); c.restore(); }
}

// ---- 標題 ----

function drawTitle(view, hasSave, dt) {
  const { canvas, ctx: c } = view, k = canvas.width / VIEW_W, t = view.t += dt;
  c.setTransform(k, 0, 0, k, 0, 0);
  // 從井底往上看：一圈一圈的井壁，最上面是一小片天
  box(c, 0, 0, VIEW_W, VIEW_H, '#0b2226');
  const cx = 336, cy = 104;
  for (let i = 9; i >= 0; i--) {
    const r = 22 + i * i * 3.1 + i * 9, a = i / 9;
    dot(c, cx + (view.calm ? 0 : Math.sin(t * 0.3) * a * 6), cy + a * 26, r, ['#d9f2dc', '#8fd0b8', '#5fa898', '#458a80', '#34716b', '#285c59', '#1f4b4b', '#183d3f', '#123236', '#0e292d'][i]);
    if (i > 1) for (let b = 0; b < 14; b++) {
      const q = b * Math.PI / 7 + i * 0.22;
      line(c, [[cx + Math.cos(q) * r * 0.86, cy + a * 26 + Math.sin(q) * r * 0.86], [cx + Math.cos(q) * r * 0.98, cy + a * 26 + Math.sin(q) * r * 0.98]], b % 5 === 0 ? COLOR.rust : 'rgba(8,26,29,.55)', 1.5 + a * 3);
    }
  }
  box(c, 0, 236, VIEW_W, 36, LOOKS.plant.wallDark); box(c, 0, 236, VIEW_W, 3, COLOR.edge); box(c, 0, 236, VIEW_W, 1, COLOR.edgeLit);
  c.save();
  halo(c, 336, 190, 100 + Math.sin(t * 2) * 3, 0.6);
  c.translate(336, 236); c.scale(3, 3); c.translate(-5, -18);
  drawHero(c, { ...newHero(0, 0), face: -1, ground: true }, t);
  c.restore();
  text(c, '鏽井', 38, 80, 58, COLOR.text, 'left', 900);
  text(c, '地下水廠停了三十年，井口的燈還亮著。', 40, 126, 12.5, COLOR.text);
  const rows = [['← →', '移動'], ['空白鍵', '跳（按久跳得高）'], ['X', '用扳手攻擊'], ['↑', '使用'], ['M', '地圖']];
  rows.forEach(([a, b], i) => { text(c, a, 40, 152 + i * 15, 11, COLOR.glow, 'left', 700); text(c, b, 88, 152 + i * 15, 11, COLOR.text); });
  text(c, hasSave ? '空白鍵　繼續上次的進度　　R　重新開始' : '空白鍵　開始', 40, 257, 11.5, COLOR.text, 'left', 700);
}
