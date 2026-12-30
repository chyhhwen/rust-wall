// 遊戲規則。這個檔案不碰畫面、聲音和鍵盤，所以測試可以直接在 Node 裡跑。
// 單位：像素和秒。x、y 都是左上角。
const HERO = {
  w: 10, h: 18, speed: 112, boost: 430, accel: 1100, airAccel: 800, gravity: 900, jump: 316, fall: 360,
  coyote: 0.09, buffer: 0.12, dashSpeed: 290, coveredSpeed: 64, dashTime: 0.18, dashCooldown: 0.4,
  attackTime: 0.24, reach: 25, safe: 1.1, hp: 5,
};
const HITS = { crawler: 2, moth: 2, turret: 3 };
const BOSS_HP = 20;

const overlap = (a, b) => a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y;
const midX = e => e.x + e.w / 2, midY = e => e.y + e.h / 2;
const approach = (v, to, by) => v < to ? Math.min(to, v + by) : Math.max(to, v - by);

function isSolid(world, tx, ty) {
  const ch = tileAt(world, tx, ty);
  if (ch === '%') return !world.dark && !world.soft?.includes(tx * 1000 + ty);
  if (ch === '&') return !world.flow && !world.soft?.includes(tx * 1000 + ty);
  if (ch === '*') return world.level > world.order[tx * 1000 + ty] && !world.soft?.includes(tx * 1000 + ty);
  return ch === '#' || ch === 'X' || world.shut.has(ch);
}

// 會變硬的格子有三種：鏽蟲（燈照著就硬）、死水段的鏽（水停就硬）、井底的鏽（慢慢長起來）。
// 變硬的時候剛好站在裡面的話，那幾格先不變硬，免得卡住。
function feelSoft(h, world) {
  const wasSoft = (ch, id) => ch === '%' ? h.wasCovered : ch === '&' ? h.wasFlow : ch === '*' && h.wasLevel <= world.order[id];
  const isSoft = (ch, id) => ch === '%' ? h.covered : ch === '&' ? world.flow : ch !== '*' || world.level <= world.order[id];
  const soft = [];
  if ((h.wasCovered && !h.covered) || (h.wasFlow && !world.flow) || world.level > h.wasLevel || h.soft) {
    for (let ty = Math.floor(h.y / TILE); ty <= Math.floor((h.y + h.h - 0.001) / TILE); ty++) {
      for (let tx = Math.floor(h.x / TILE); tx <= Math.floor((h.x + h.w - 0.001) / TILE); tx++) {
        const id = tx * 1000 + ty, ch = tileAt(world, tx, ty);
        if (!isSoft(ch, id) && (wasSoft(ch, id) || h.soft?.includes(id))) soft.push(id);
      }
    }
  }
  h.wasCovered = h.covered;
  h.wasFlow = world.flow;
  h.wasLevel = world.level;
  h.soft = soft.length ? soft : null;
  world.dark = h.covered;
  world.soft = h.soft;
}

// 死水段的水：流 4.5 秒、停 3.5 秒，一直輪流
const TIDE = 8, FLOW = 4.5;
const flowAt = t => t % TIDE < FLOW;

// 角色、敵人、頭目都用同一個移動函式。回傳撞到了什麼。
function moveBox(e, dx, dy, world, dropThrough) {
  const hit = { left: false, right: false, up: false, down: false, wall: null };
  const eps = 0.001;
  e.x += dx;
  if (dx) {
    const tx = Math.floor((dx > 0 ? e.x + e.w - eps : e.x) / TILE);
    for (let ty = Math.floor(e.y / TILE); ty <= Math.floor((e.y + e.h - eps) / TILE); ty++) {
      if (!isSolid(world, tx, ty)) continue;
      e.x = dx > 0 ? tx * TILE - e.w : (tx + 1) * TILE;
      hit[dx > 0 ? 'right' : 'left'] = true;
      hit.wall = [tx, ty];
    }
  }
  const feet = e.y + e.h;
  e.y += dy;
  if (dy) {
    const ty = Math.floor((dy > 0 ? e.y + e.h - eps : e.y) / TILE);
    for (let tx = Math.floor(e.x / TILE); tx <= Math.floor((e.x + e.w - eps) / TILE); tx++) {
      const platform = dy > 0 && !dropThrough && tileAt(world, tx, ty) === '=' && feet <= ty * TILE + 0.01;
      if (!isSolid(world, tx, ty) && !platform) continue;
      e.y = dy > 0 ? ty * TILE - e.h : (ty + 1) * TILE;
      hit[dy > 0 ? 'down' : 'up'] = true;
    }
  }
  return hit;
}

function newHero(x, y) {
  return {
    x, y, w: HERO.w, h: HERO.h, vx: 0, vy: 0, face: 1, ground: false,
    coyote: 0, buffer: 0, dashT: 0, dashCd: 0, airDash: true, stunT: 0,
    attackT: 0, swing: 0, safeT: 0, hp: HERO.hp, maxHp: HERO.hp, hasDash: false, hasShade: false, covered: false, wasCovered: false, wasFlow: true, wasLevel: 0, soft: null, hasBoost: false, boostT: 0, out: false,
  };
}

// 只管走、跳、衝刺。檢查地圖走不走得通時，也是用這一個。
function moveHero(h, inp, world, dt) {
  const ev = { jumped: false, landed: false, dashed: false, rust: null, boosted: false };
  feelSoft(h, world);
  h.coyote = h.ground ? HERO.coyote : Math.max(0, h.coyote - dt);
  h.buffer = inp.jumpP ? HERO.buffer : Math.max(0, h.buffer - dt);
  h.dashCd = Math.max(0, h.dashCd - dt);
  h.stunT = Math.max(0, h.stunT - dt);
  h.boostT = Math.max(0, h.boostT - dt);
  const dir = h.stunT > 0 ? 0 : (inp.right ? 1 : 0) - (inp.left ? 1 : 0);

  if (h.hasDash && !h.out && inp.dashP && h.dashCd === 0 && h.airDash && h.stunT === 0) {
    if (dir) h.face = dir;
    if (h.hasBoost && inp.up) { h.vy = -HERO.boost; h.boostT = 0.4; h.ground = false; ev.boosted = true; }
    else h.dashT = HERO.dashTime;
    h.dashCd = HERO.dashTime + HERO.dashCooldown;
    h.airDash = false;
    ev.dashed = true;
  }
  const speed = h.covered ? HERO.coveredSpeed : HERO.speed; // 摸黑走得比較慢
  if (h.dashT > 0) {
    h.dashT = Math.max(0, h.dashT - dt);
    h.vx = h.face * HERO.dashSpeed;
    h.vy = 0;
  } else {
    if (dir && h.attackT === 0) h.face = dir;
    if (h.stunT === 0) {
      if (Math.abs(h.vx) > speed) h.vx = approach(h.vx, dir * speed, 2400 * dt);
      else h.vx = approach(h.vx, dir * speed, (h.ground ? HERO.accel : HERO.airAccel) * dt);
    }
    if (h.buffer > 0 && h.coyote > 0 && h.stunT === 0 && !inp.down) {
      h.vy = -HERO.jump;
      h.buffer = h.coyote = 0;
      h.ground = false;
      ev.jumped = true;
    }
    // 提早放開跳躍鍵，就跳得比較低
    const pull = h.vy < 0 && !inp.jump && h.boostT === 0 ? 2.2 : 1;
    h.vy = Math.min(HERO.fall, h.vy + HERO.gravity * pull * dt);
  }

  const wasDash = h.dashT > 0 || (ev.dashed && !ev.boosted);
  const hit = moveBox(h, h.vx * dt, h.vy * dt, world, inp.down);
  if (hit.wall) {
    if (wasDash && tileAt(world, ...hit.wall) === 'X') ev.rust = hit.wall;
    h.vx = 0;
    h.dashT = 0;
  }
  ev.landed = hit.down && !h.ground;
  if (h.dashT === 0) h.ground = hit.down;
  if (hit.down || hit.up) h.vy = 0;
  if (h.ground) h.airDash = true;
  return ev;
}

function touchesAcid(e, world) {
  const y = Math.floor((e.y + e.h - 1) / TILE);
  for (let x = Math.floor((e.x + 2) / TILE); x <= Math.floor((e.x + e.w - 2) / TILE); x++) {
    const ch = tileAt(world, x, y);
    if (ch === '^' || (ch === 'F' && world.flood) || (ch === '~' && !world.clean)) return true;
  }
  return false;
}

// ---- 一局遊戲 ----

function newGame(save) {
  const world = buildWorld();
  const g = {
    world, mode: 'play', hero: null, room: null, foes: [], shots: [], drops: [], boss: null, roll: null, brush: null, echo: 0, pump: null, jets: [], tide: 0, valve: null, flee: null, day: null, ending: '', power: 1,
    seen: new Set(save?.seen), taken: new Set(save?.taken), broken: save?.broken ?? [],
    bossDead: save?.bossDead ?? false, done: save?.done ?? false,
    act: 1, doorOpen: false, time: save?.time ?? 0, deaths: save?.deaths ?? 0,
    respawn: save?.respawn ?? null, safe: null,
    prev: {}, stopT: 0, shake: 0, fade: 1, msg: null, near: null,
    cam: { x: 0, y: 0 }, seed: 7, modeT: 0,
    fx: [], sounds: [], saveNow: false,
  };
  for (const [x, y] of g.broken) for (const [cx, cy] of rustCluster(world, x, y)) world.grid[cy][cx] = '.';
  const start = world.markers.find(m => m.ch === '@');
  const at = g.respawn ?? { x: start.tx * TILE + 3, y: start.ty * TILE - 2 };
  g.hero = newHero(at.x, at.y);
  g.hero.hasDash = save?.hasDash ?? false;
  g.hero.hasShade = save?.hasShade ?? false;
  g.hero.hasBoost = save?.hasBoost ?? false;
  g.hero.hp = g.hero.maxHp = save?.maxHp ?? HERO.hp;
  g.safe = { x: at.x, y: at.y };
  enterRoom(g, roomAt(midX(g.hero), midY(g.hero)));
  if (save?.day > 10) g.day = newDay(g, 11);
  else if (save?.day) startDay(g, save.day);
  if (!save) tell(g, 'intro', STORY.intro, 'play');
  return g;
}

function saveData(g) {
  return {
    respawn: g.respawn, seen: [...g.seen], taken: [...g.taken], broken: g.broken, bossDead: g.bossDead,
    done: g.done, time: g.time, deaths: g.deaths, hasDash: g.hero.hasDash, hasShade: g.hero.hasShade, hasBoost: g.hero.hasBoost, maxHp: g.hero.maxHp, day: g.day?.n,
  };
}

// 每次結果都一樣的亂數，測試才能重播
function rand(g) {
  g.seed = (g.seed * 16807) % 2147483647;
  return g.seed / 2147483647;
}

// 一頁一頁講故事，講完接到 then。scene 決定畫什麼背景
function tell(g, scene, pages, then) {
  Object.assign(g, { mode: 'tell', modeT: 0, scene, pages, page: 0, then });
}

const say = (g, text, t = 3) => { g.msg = { text, t }; };
const markerId = m => m.tx + ',' + m.ty;

function enterRoom(g, room) {
  startFlee(g, room);
  g.room = room;
  g.foes = [];
  g.shots = [];
  g.drops = [];
  g.boss = null;
  g.roll = null;
  g.brush = null;
  g.echo = 0;
  g.pump = null;
  g.jets = [];
  g.valve = null;
  g.world.level = 0;
  g.world.shut.delete('G');
  setDoors(g);
  g.fade = 1;
  for (const m of g.world.markers) {
    if (m.room !== room || g.day) continue; // 流十天的時候，水廠裡沒有蟲了
    const foot = (m.ty + 1) * TILE, cx = m.tx * TILE + TILE / 2;
    if (m.ch === 'c') g.foes.push({ kind: 'crawler', x: cx - 7, y: foot - 11, w: 14, h: 11, vx: -28, vy: 0, hp: HITS.crawler, t: 0, hurtT: 0 });
    if (m.ch === 'm') g.foes.push({ kind: 'moth', x: cx - 6, y: foot - 13, w: 12, h: 10, vx: 0, vy: 0, hx: cx - 6, hy: foot - 13, hp: HITS.moth, t: m.tx, hurtT: 0 });
    if (m.ch === 't') g.foes.push({ kind: 'turret', x: cx - 7, y: foot - 15, w: 14, h: 15, vx: 0, vy: 0, hp: HITS.turret, t: 1, hurtT: 0 });
    if (m.ch === 'B' && !g.bossDead) {
      g.boss = { x: cx - 26, y: foot - 44, w: 52, h: 44, vx: 0, vy: 0, face: -1, hp: BOSS_HP, state: 'sleep', t: 0, hurtT: 0, last: '', turn: 0 };
    }
  }
  if (room.id === 'beds' && !g.taken.has('roll')) {
    g.roll = { x: (room.x * CELL_W + 60) * TILE, y: room.y * CELL_H * TILE + 5 * TILE, w: 30, vx: 0, dir: 1, state: 'patrol', t: 0, claw: 0, goal: 0 };
    if (allAnswered(g)) Object.assign(g.roll, { state: 'ask', goal: beds(g)[6].tx * TILE + 8 });
  }
  if (room.id === 'brush') {
    const x = (room.x * CELL_W + 12) * TILE;
    g.brush = { x, y: (room.y * CELL_H + 15) * TILE - 36, w: 46, h: 36, vx: 0, vy: 0, dir: -1, state: g.taken.has('wall') ? 'stuck' : 'scrub', t: 0, hits: 0 };
  }
  if (room.id === 'pump') {
    const floor = (room.y * CELL_H + 15) * TILE;
    g.pump = { x: (room.x * CELL_W + 40) * TILE, y: floor - 74, w: 70, h: 74, hits: 0, guard: false, jetT: 1 };
  }
  if (room.id === 'bottom' && !g.taken.has('valve')) g.valve = { state: gatesOpen(g) < 3 ? 'pull' : 'look', t: 0.6, page: 0, sealed: 0 };
  if (room.id === 'spill' && !g.taken.has('act4')) {
    g.taken.add('act4');
    g.saveNow = true;
    g.act = 4;
    tell(g, 'spill', STORY.spill, 'end');
  }
  if (room.id === 'descent' && !g.taken.has('act2')) {
    g.taken.add('act2');
    g.saveNow = true;
    g.act = 2;
    tell(g, 'descent', STORY.descent, 'end');
  }
  moveCamera(g, 1);
}

// 鐵門：總閥打開後才開，拉下拉桿就關上，之後敲門會再開到離開這兩個房間為止。
// taken 除了撿到的東西，也記做過的事：lever 拉過桿、roll 點完名、act2 走完第二段、voice 會放錄音、
// knock 敲過管子、wall 大刷撞破牆、met 遇到阿讓、
// pump 撞爛二號幫浦的鐘、act4 走完第四段、
// valve 放開深閥、boost 拿到第二組推進器、act5 走完第五段、
// flee 開始逃水、out 燈滅了、found 門開了。
function setDoors(g) {
  const { shut } = g.world, near = g.room.id === 'core' || g.room.id === 'door';
  if (!near) g.doorOpen = false;
  const open = g.done && (!g.taken.has('lever') || g.doorOpen || g.taken.has('found'));
  open ? shut.delete('K') : shut.add('K');
  g.taken.has('roll') ? shut.delete('Y') : shut.add('Y');
  g.world.flood = !g.taken.has('lever');
  g.taken.has('knock') ? shut.delete('U') : shut.add('U');
  for (const [ch, deed] of [['Z', 'wall'], ['J', 'met'], ['I', 'pump'], ['M', 'boost'], ['u', 'act5']]) g.taken.has(deed) ? shut.delete(ch) : shut.add(ch);
  g.world.clean = g.taken.has('pump');
}

function moveCamera(g, k) {
  const r = g.room, W = CELL_W * TILE, H = CELL_H * TILE, c = g.cam;
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
  const x = clamp(midX(g.hero) + g.hero.face * 28 - W / 2, r.x * W, (r.x + r.w - 1) * W);
  const y = clamp(midY(g.hero) - H / 2, r.y * H, (r.y + r.h - 1) * H);
  c.x += (x - c.x) * k;
  c.y += (y - c.y) * k;
}

// held：這一刻按著哪些鍵（left right up down jump attack dash cover voice map pause）
function update(g, held, dt) {
  const inp = { ...held };
  for (const k of ['jump', 'attack', 'dash', 'up', 'voice', 'map', 'pause']) inp[k + 'P'] = !!held[k] && !g.prev[k];
  g.prev = { ...held };
  g.modeT += dt;
  g.fade = Math.max(0, g.fade - dt * 3.5);
  g.shake = Math.max(0, g.shake - dt * 2.5);
  if (g.msg && (g.msg.t -= dt) <= 0) g.msg = null;

  const go = mode => { g.mode = mode; g.modeT = 0; };
  if (g.mode === 'map' || g.mode === 'pause') {
    if (inp.mapP || inp.pauseP || (g.mode === 'pause' && inp.jumpP)) go('play');
    return;
  }
  if (g.mode === 'tell') {
    if (g.modeT > 0.3 && (inp.jumpP || inp.attackP || inp.dashP || inp.upP)) {
      g.modeT = 0;
      if (g.pages === STORY.flee.voice && g.page === 3) g.sounds.push('knock'); // 門外敲回來
      if (++g.page >= g.pages.length) {
        go('play');
        if (typeof g.then === 'function') g.then();
        else go(g.then);
      }
    }
    return;
  }
  if (g.mode === 'got' || g.mode === 'end') {
    if (g.modeT > 0.8 && (inp.jumpP || inp.attackP || inp.dashP)) {
      if (g.mode === 'end' && g.act === 1) say(g, STORY.door.open, 5);
      go('play');
      if (g.ending === 'shut') startDay(g, g.day.n); // 關上以後，可以回到那一天重來
      g.ending = '';
    }
    return;
  }
  if (g.mode === 'dead') {
    if (g.modeT > 1.3) revive(g);
    return;
  }
  if (inp.mapP) return go('map');
  if (inp.pauseP) return go('pause');

  g.time += dt;
  if (g.stopT > 0) { g.stopT -= dt; return; }

  updateTide(g, dt);
  if (g.flee) updateFlee(g, g.flee, dt);
  if (g.day && updateDay(g, g.day, inp, dt)) return moveCamera(g, 1 - Math.pow(0.0005, dt));
  if (g.mode !== 'play') return;
  if (g.valve && updateValve(g, g.valve, inp, dt)) return moveCamera(g, 1 - Math.pow(0.0005, dt));
  updateHero(g, inp, dt);
  if (g.mode !== 'play') return;
  updateFoes(g, dt);
  if (g.roll) updateRoll(g, g.roll, inp, dt);
  if (g.echo > 0 && (g.echo -= dt) <= 0) hearEcho(g);
  if (g.brush) updateBrush(g, g.brush, dt);
  if (g.pump) updatePump(g, g.pump, dt);
  if (g.boss) updateBoss(g, g.boss, dt);
  updateShots(g, dt);
  moveCamera(g, 1 - Math.pow(0.0005, dt));
}

function updateHero(g, inp, dt) {
  const h = g.hero, world = g.world;
  h.safeT = Math.max(0, h.safeT - dt);
  h.attackT = Math.max(0, h.attackT - dt);
  h.swing = Math.max(0, h.swing - dt);

  h.covered = h.hasShade && !!inp.cover;
  const ev = moveHero(h, inp, world, dt);
  if (ev.jumped) { g.sounds.push('jump'); g.fx.push({ k: 'dust', x: midX(h), y: h.y + h.h }); }
  if (ev.landed) g.fx.push({ k: 'dust', x: midX(h), y: h.y + h.h });
  if (ev.dashed) g.sounds.push('dash');
  if (ev.boosted && g.flee) g.power = Math.max(0.3, g.power - 0.16); // 逃水的時候，噴一次燈就暗一點
  if (h.dashT > 0 || h.boostT > 0.15) g.fx.push({ k: 'steam', x: midX(h), y: midY(h) });
  if (ev.rust) breakRust(g, ev.rust);

  const room = roomAt(midX(h), midY(h));
  if (room && room !== g.room) {
    // 從下面跳進上一層時多推一把，才不會又掉回去
    if (room.y * CELL_H * TILE < g.room.y * CELL_H * TILE && h.vy < 0) h.vy = Math.min(h.vy, -250);
    enterRoom(g, room);
    g.safe = { x: h.x, y: h.y };
    if (g.day?.n === 3) return endShut(g); // 第三天走開，別人就去關
    if (room.id === 'door' && world.flood) say(g, STORY.door.flood, 5);
  }
  const cell = Math.floor(midX(h) / TILE / CELL_W) + ',' + Math.floor(midY(h) / TILE / CELL_H);
  if (!g.seen.has(cell)) g.seen.add(cell);
  if (g.mode !== 'play') return;

  // 記住最後一塊站得穩的地，掉進酸水就回到這裡
  if (h.ground && !nearAcid(h, world)) g.safe = { x: h.x, y: h.y };
  if (touchesAcid(h, world)) {
    g.fx.push({ k: 'splash', x: midX(h), y: h.y + h.h });
    hurtHero(g, midX(h), true);
    if (g.mode === 'play') {
      Object.assign(h, { x: g.safe.x, y: g.safe.y, vx: 0, vy: 0, stunT: 0.35, dashT: 0 });
      g.fade = 0.8;
    }
  }

  if (inp.attackP && h.attackT === 0 && h.dashT === 0 && h.stunT === 0) {
    h.attackT = HERO.attackTime + 0.06;
    h.swing = HERO.attackTime;
    h.struck = new Set();
    g.sounds.push('swing');
  }
  if (h.swing > HERO.attackTime - 0.15) strike(g);

  g.near = null;
  if (inp.voiceP && g.taken.has('voice') && !g.roll) playVoice(g);
  for (const m of world.markers) {
    if (m.room !== g.room || Math.abs(m.tx * TILE + 8 - midX(h)) > 18 || Math.abs(m.ty * TILE + 8 - midY(h)) > 20) continue;
    if ('DHC'.includes(m.ch)) pickUp(g, m);
    if (m.ch === 'S') { g.near = '休息並存檔'; if (inp.upP && h.ground) rest(g, m); }
    if (m.ch === 'N') {
      g.near = g.taken.has(markerId(m)) ? '再看一次巡檢卡' : '看巡檢卡';
      if (inp.upP) {
        g.taken.add(markerId(m));
        g.saveNow = true;
        tell(g, 'card', [STORY.cards[m.room.id]], 'play');
      }
    }
    if (m.ch === 'V' && g.bossDead && !g.done) { g.near = '轉開總閥'; if (inp.upP) finish(g); }
    if (m.ch === 'V' && g.day && g.day.n < 10) nearValve(g, g.day, inp, dt);
    if (m.ch === 'h' && g.day?.n === 10) { g.near = '跳上鉤子'; if (inp.upP) hang(g, m); }
    if (m.ch === 'W' && !g.flee && !(m.room.id === 'door' && g.taken.has('found'))) { g.near = '看一看'; if (inp.upP) tell(g, 'talk', [STORY.looks[m.room.id]], 'play'); }
    if (m.ch === 'T' && world.flood) { g.near = '拉下拉桿'; if (inp.upP) pullLever(g); }
    if (m.ch === 'O' && g.flee) { g.near = '敲門'; if (inp.upP) knockDoor(g, g.flee); }
    else if (m.ch === 'O' && g.done && world.shut.has('K')) {
      g.near = m.room.id === 'door' ? '把燈貼在門上' : '叫老柵開門';
      if (inp.upP) { g.doorOpen = true; setDoors(g); g.sounds.push('gate'); say(g, STORY.door.warm); }
    }
    if (m.ch === 'v' && g.valve?.state === 'swap') { g.near = '按住，拉住拉桿'; if (inp.up && h.ground) holdValve(g, m); }
    if (m.ch === 'j' && g.taken.has('valve')) pickUp(g, m);
    if (m.ch === '!' && h.ground && !g.taken.has('act5')) {
      g.taken.add('act5');
      g.saveNow = true;
      g.act = 5;
      tell(g, 'rise', STORY.rise, 'end');
    }
    if (m.ch === 'P') { g.near = '敲管子'; if (inp.upP) knock(g, m); }
    if (m.ch === 'A' && g.taken.has('wall') && !g.taken.has('met')) meet(g);
    if (m.ch === 'R') ringBell(g, m, inp);
  }
}

function nearAcid(h, world) {
  const y = Math.floor((h.y + h.h + 1) / TILE);
  const x0 = Math.floor((h.x - 6) / TILE), x1 = Math.floor((h.x + h.w + 6) / TILE);
  for (let x = x0; x <= x1; x++) {
    if (!isSolid(world, x, y) && tileAt(world, x, y) !== '=') return true;
    if ('%&'.includes(tileAt(world, x, y))) return true; // 隨時會散開，不算站得穩
  }
  return false;
}

const swingBox = h => ({ x: h.face > 0 ? h.x + h.w - 4 : h.x + 4 - HERO.reach, y: h.y - 5, w: HERO.reach, h: h.h + 8 });

function strike(g) {
  const h = g.hero, box = swingBox(h);
  for (const f of g.boss ? [...g.foes, g.boss] : g.foes) {
    if (h.struck.has(f) || !overlap(box, f) || f.state === 'sleep' || f.state === 'dying') continue;
    h.struck.add(f);
    f.hp--;
    f.hurtT = 0.14;
    g.stopT = 0.045;
    g.fx.push({ k: 'spark', x: (midX(h) + h.face * 18 + midX(f)) / 2, y: Math.max(f.y + 4, Math.min(f.y + f.h - 4, midY(h))) });
    g.sounds.push('hit');
    if (f === g.boss) continue;
    if (f.kind === 'moth') { f.vx = h.face * 150; f.vy = -30; }
    if (f.kind === 'crawler') moveBox(f, h.face * 6, 0, g.world);
    if (f.hp <= 0) {
      g.fx.push({ k: 'burst', x: midX(f), y: midY(f) });
      g.sounds.push('break');
      if (h.hp < h.maxHp && rand(g) < 0.4) g.drops.push({ x: midX(f) - 4, y: midY(f) - 4, w: 8, h: 8, vx: 0, vy: -120, t: 9 });
    }
  }
  g.foes = g.foes.filter(f => f.hp > 0);
  if (g.day && !h.struck.has('pumps')) wakeMachine(g, g.day, box);
  if (g.pump && !h.struck.has('pump') && overlap(box, g.pump)) { h.struck.add('pump'); wakePump(g); }

  // 用扳手敲鏽牆只會響，提醒玩家要找別的方法
  const tx = Math.floor((h.face > 0 ? box.x + box.w : box.x) / TILE), ty = Math.floor(midY(h) / TILE);
  if (!h.struck.has('rust') && tileAt(g.world, tx, ty) === 'X') {
    h.struck.add('rust');
    g.sounds.push('clank');
    g.fx.push({ k: 'spark', x: midX(h) + h.face * 20, y: midY(h) });
    say(g, h.hasDash ? '用衝刺撞開它。' : '鏽得太厚，扳手敲不開，要更大的衝力。');
  }
}

function breakRust(g, [tx, ty]) {
  for (const [x, y] of rustCluster(g.world, tx, ty)) {
    g.world.grid[y][x] = '.';
    g.fx.push({ k: 'burst', x: x * TILE + 8, y: y * TILE + 8 });
  }
  g.broken.push([tx, ty]);
  if (g.valve) openGate(g, g.valve);
  g.shake = 0.6;
  g.stopT = 0.06;
  g.sounds.push('break');
}

function pickUp(g, m) {
  if (g.taken.has(markerId(m))) return;
  g.taken.add(markerId(m));
  g.hero.vx = 0;
  if (m.ch === 'D') g.hero.hasDash = true;
  if (m.ch === 'C') g.hero.hasShade = true;
  if (m.ch === 'j') { g.hero.hasBoost = true; g.taken.add('boost'); setDoors(g); }
  if (m.ch === 'H') g.hero.maxHp++;
  g.hero.hp = g.hero.maxHp;
  g.got = m.ch;
  g.mode = 'got';
  g.modeT = 0;
  g.saveNow = true;
  g.sounds.push('item');
}

function rest(g, m) {
  g.hero.hp = g.hero.maxHp;
  g.respawn = { x: m.tx * TILE + 3, y: (m.ty + 1) * TILE - HERO.h };
  const h = g.hero;
  enterRoom(g, g.room);
  g.fade = 0.6;
  g.saveNow = true;
  g.fx.push({ k: 'charge', x: midX(h), y: midY(h) });
  g.sounds.push('save');
  say(g, '電充飽了，進度已存。');
}

function finish(g) {
  if (g.done) return;
  g.done = true;
  g.act = 1;
  setDoors(g);
  tell(g, 'ending', STORY.ending, 'end');
  g.saveNow = true;
  g.sounds.push('item');
}

function pullLever(g) {
  g.taken.add('lever');
  g.doorOpen = false;
  setDoors(g);
  g.shake = 0.8;
  g.saveNow = true;
  g.sounds.push('gate');
  tell(g, 'talk', STORY.door.shut, 'play');
}

function hurtHero(g, fromX, always) {
  const h = g.hero;
  if (!always && (h.safeT > 0 || h.dashT > 0)) return;
  h.hp--;
  h.safeT = HERO.safe;
  h.stunT = 0.18;
  h.dashT = 0;
  h.vx = midX(h) < fromX ? -150 : 150;
  h.vy = -170;
  h.ground = false;
  g.stopT = 0.08;
  g.shake = 0.5;
  g.fx.push({ k: 'spark', x: midX(h), y: midY(h) });
  g.sounds.push('hurt');
  if (h.hp <= 0) {
    g.mode = 'dead';
    g.modeT = 0;
    g.deaths++;
    g.fx.push({ k: 'burst', x: midX(h), y: midY(h) });
    g.sounds.push('dead');
  }
}

// 倒下後回到上次的充電站，拿到的東西和地圖都留著
function revive(g) {
  const start = g.world.markers.find(m => m.ch === '@');
  const at = g.respawn ?? { x: start.tx * TILE + 3, y: start.ty * TILE };
  Object.assign(g.hero, { x: at.x, y: at.y, vx: 0, vy: at.vy ?? 0, stunT: 0, dashT: 0, safeT: 1, hp: g.hero.maxHp });
  g.mode = 'play';
  g.safe = { x: at.x, y: at.y };
  enterRoom(g, roomAt(midX(g.hero), midY(g.hero)));
}

// ---- 敵人 ----

function updateFoes(g, dt) {
  const h = g.hero;
  for (const f of g.foes) {
    f.t += dt;
    f.hurtT = Math.max(0, f.hurtT - dt);
    if (f.kind === 'crawler' && f.hurtT === 0) {
      const ahead = Math.floor((f.vx > 0 ? f.x + f.w + 1 : f.x - 1) / TILE);
      const below = Math.floor((f.y + f.h + 2) / TILE);
      const edge = !isSolid(g.world, ahead, below) && tileAt(g.world, ahead, below) !== '=';
      if (edge || moveBox(f, f.vx * dt, 0, g.world).wall) f.vx = -f.vx;
    }
    if (f.kind === 'moth') {
      const dx = midX(h) - midX(f), dy = midY(h) - 4 - midY(f), d = Math.hypot(dx, dy) || 1;
      const chase = d < 125 && !h.covered;
      const tx = chase ? dx / d * 58 : (f.hx - f.x) * 0.8, ty = chase ? dy / d * 58 : (f.hy - f.y) * 0.8;
      f.vx = approach(f.vx, tx, 130 * dt);
      f.vy = approach(f.vy, ty + Math.sin(f.t * 5) * 22, 170 * dt);
      moveBox(f, f.vx * dt, f.vy * dt, g.world);
    }
    if (f.kind === 'turret') {
      const dx = midX(h) - midX(f);
      if (Math.abs(dx) < 190 && Math.abs(midY(h) - midY(f)) < 90) {
        if (f.t > 2.3) { f.t = 0; lob(g, midX(f), f.y, dx); }
      } else f.t = Math.min(f.t, 1.4);
    }
    if (overlap(h, f)) hurtHero(g, midX(f));
  }
  for (const d of g.drops) {
    d.t -= dt;
    d.vy = Math.min(200, d.vy + 500 * dt);
    if (moveBox(d, 0, d.vy * dt, g.world).down) d.vy = 0;
    if (overlap(h, d)) { d.t = 0; h.hp = Math.min(h.maxHp, h.hp + 1); g.sounds.push('heal'); g.fx.push({ k: 'charge', x: midX(h), y: midY(h) }); }
  }
  g.drops = g.drops.filter(d => d.t > 0);
}

// 拋一滴鏽水，剛好落在 dx 遠的地方
function lob(g, x, y, dx) {
  const up = 230, gravity = 420, t = 2 * up / gravity;
  g.shots.push({ kind: 'drop', x: x - 4, y: y - 4, w: 8, h: 8, vx: dx / t, vy: -up, g: gravity, t: 4 });
  g.sounds.push('spit');
}

function updateShots(g, dt) {
  for (const s of g.shots) {
    s.t -= dt;
    s.vy += s.g * dt;
    const hit = moveBox(s, s.vx * dt, s.vy * dt, g.world);
    if (hit.wall || (hit.down && s.kind === 'drop') || hit.up) {
      s.t = 0;
      g.fx.push({ k: 'splash', x: midX(s), y: s.y + s.h });
    }
    if (hit.down) s.vy = 0;
    if (overlap(g.hero, s)) hurtHero(g, midX(s));
  }
  g.shots = g.shots.filter(s => s.t > 0);
}

// ---- 頭目：老柵 ----
// 三招都先有預備動作（wind），招式做完會停一下（rest），那時最好打。

function updateBoss(g, b, dt) {
  const h = g.hero, half = b.hp <= BOSS_HP / 2, left = g.room.x * CELL_W * TILE;
  const to = (state, t) => { b.state = state; b.t = t; };
  b.t -= dt;
  b.hurtT = Math.max(0, b.hurtT - dt);

  if (b.state === 'sleep') {
    if (h.x > left + 4.5 * TILE) {
      g.world.shut.add('G');
      g.shake = 0.7;
      g.sounds.push('gate');
      say(g, STORY.boss.wake, 2.6);
      to('wake', 1.3);
    }
    return;
  }
  if (b.state === 'dying') {
    if (Math.floor(b.t * 8) !== Math.floor((b.t + dt) * 8)) {
      g.fx.push({ k: 'burst', x: b.x + rand(g) * b.w, y: b.y + rand(g) * b.h });
      g.sounds.push('hit');
    }
    if (b.t <= 0) {
      g.boss = null;
      g.bossDead = true;
      g.world.shut.delete('G');
      g.shake = 1;
      g.saveNow = true;
      g.sounds.push('break');
      say(g, '去右邊轉開總閥。', 5);
    }
    return;
  }
  if (b.hp <= 0) {
    g.shots = [];
    b.vx = 0;
    g.sounds.push('dead');
    say(g, STORY.boss.down, 3);
    return to('dying', 2.6);
  }

  if (half && !b.asked) { b.asked = true; say(g, STORY.boss.half, 2.6); }
  b.vy += HERO.gravity * dt;
  const hit = moveBox(b, b.vx * dt, b.vy * dt, g.world, true);
  if (hit.down) b.vy = 0;

  if (b.state === 'wake' || b.state === 'rest') {
    b.vx = 0;
    if (b.t <= 0) {
      const moves = ['charge', 'slam', 'spit'].filter(m => m !== b.last);
      b.last = b.turn++ === 0 ? 'charge' : moves[Math.floor(rand(g) * moves.length)];
      b.face = midX(h) < midX(b) ? -1 : 1;
      to('wind', half ? 0.48 : 0.65);
      g.sounds.push('wind');
    }
  } else if (b.state === 'wind') {
    if (b.t <= 0) {
      if (b.last === 'charge') { b.vx = b.face * (half ? 235 : 195); to('charge', 3); }
      if (b.last === 'slam') {
        b.vy = -400;
        b.vx = (midX(h) - midX(b)) / (800 / HERO.gravity);
        to('slam', 3);
      }
      if (b.last === 'spit') {
        for (let i = 0, n = half ? 5 : 3; i < n; i++) lob(g, midX(b), b.y, midX(h) - midX(b) + (i - (n - 1) / 2) * 62);
        to('rest', half ? 0.8 : 1.1);
      }
    }
  } else if (b.state === 'charge' && hit.wall) {
    g.shake = 0.7;
    g.sounds.push('gate');
    g.fx.push({ k: 'dust', x: b.face > 0 ? b.x + b.w : b.x, y: b.y + b.h });
    to('rest', half ? 0.9 : 1.2);
  } else if (b.state === 'slam' && hit.down) {
    g.shake = 0.8;
    g.sounds.push('gate');
    for (const d of [-1, 1]) g.shots.push({ kind: 'wave', x: midX(b) + d * 20 - 5, y: b.y + b.h - 11, w: 10, h: 11, vx: d * 165, vy: 0, g: 600, t: 2.4 });
    to('rest', half ? 0.75 : 1);
  }
  if (overlap(h, { x: b.x + 5, y: b.y + 6, w: b.w - 10, h: b.h - 6 })) hurtHero(g, midX(b));
}

// ---- 點名機 ----
// 掛在天花板的軌道上，只看得到「會動的光」。遮住燈，或亮著但站著不動，牠就找不到你。
// 遮著燈按鈴，牠才會當成本人；聽到「到」牠會過去看，所以按完要趕快離開。

const allAnswered = g => beds(g).slice(0, 6).every(m => g.taken.has(markerId(m)));
const beds = g => g.world.markers.filter(m => m.ch === 'R');

function ringBell(g, m, inp) {
  const n = beds(g).indexOf(m), id = markerId(m);
  if (!g.roll || g.taken.has(id)) return;
  if (n === 6) {
    if (g.taken.has('voice')) g.near = '第七張床，鈴鏽死了';
    else { g.near = '按鈴'; if (inp.upP) { g.sounds.push('clank'); say(g, '第七張床的鈴鏽死了。'); } }
    return;
  }
  g.near = '替他答「到」';
  if (!inp.upP) return;
  // 亮著燈去按，牠看得出來你不是本人
  if (!g.hero.covered) {
    say(g, STORY.roll.fake(n), 2.4);
    g.sounds.push('wind');
    if (!['drop', 'lift'].includes(g.roll.state)) Object.assign(g.roll, { state: 'listen', goal: m.tx * TILE + 8, t: 0 });
    return;
  }
  g.taken.add(id);
  g.saveNow = true;
  g.sounds.push('bell');
  say(g, STORY.roll.here[n], 1.8);
  Object.assign(g.roll, allAnswered(g) ? { state: 'ask', goal: beds(g)[6].tx * TILE + 8 } : { state: 'listen', goal: m.tx * TILE + 8, t: 0 });
}

function updateRoll(g, b, inp, dt) {
  const h = g.hero, left = (g.room.x * CELL_W + 4) * TILE, right = ((g.room.x + g.room.w) * CELL_W - 4) * TILE;
  const dx = midX(h) - b.x, seen = !h.covered && (Math.abs(h.vx) > 15 || !h.ground) && Math.abs(dx) < 165;
  const go = (to, speed) => {
    b.vx = approach(b.vx, Math.abs(to - b.x) < 3 ? 0 : Math.sign(to - b.x) * speed, 900 * dt);
    b.x = Math.max(left, Math.min(right, b.x + b.vx * dt));
    return Math.abs(to - b.x) < 6;
  };
  const set = (state, t = 0) => { b.state = state; b.t = t; };
  b.t -= dt;

  if (b.state === 'ask') {
    b.claw = Math.max(0, b.claw - 260 * dt);
    if (!go(b.goal, 110)) return;
    if (!g.taken.has('voice')) { g.taken.add('voice'); g.saveNow = true; }
    if (!g.msg) say(g, STORY.roll.ask, 1);
    if (Math.abs(dx) < 200) g.near = '按 B 放出燈裡的話';
    if (inp.voiceP) answer(g);
    return;
  }
  if (b.state === 'drop' || b.state === 'lift') {
    b.vx = 0;
    const floor = g.room.y * CELL_H * TILE + 15 * TILE - b.y - 22;
    if (b.state === 'drop' && b.t <= 0) {
      b.claw = Math.min(floor, b.claw + 700 * dt);
      const claw = { x: b.x - 13, y: b.y + b.claw - 4, w: 26, h: 26 };
      if (overlap(h, claw) && h.dashT === 0 && h.safeT === 0) return grab(g, b);
      if (b.claw === floor) { g.sounds.push('clank'); set('lift'); }
    }
    if (b.state === 'lift' && (b.claw = Math.max(0, b.claw - 260 * dt)) === 0) set('look', 0.7);
    return;
  }
  if (seen && b.state !== 'chase') { set('chase', 0.8); g.sounds.push('wind'); }
  if (b.state === 'patrol') {
    if (go(b.dir > 0 ? right : left, 45)) b.dir = -b.dir;
  } else if (b.state === 'listen') {
    if (go(b.goal, 190)) set('drop', 0.5);
  } else if (b.state === 'look') {
    b.vx = 0;
    if (b.t <= 0) set('patrol');
  } else if (b.state === 'chase') {
    // 爪子掉下來要時間，所以瞄準你等一下會到的地方
    if (seen) { b.t = 0.8; b.goal = midX(h) + h.vx * 0.35; }
    if (go(b.goal, 210)) set('drop', 0.15);
    else if (b.t <= 0) set('look', 0.7);
  }
}

// 抓到就扣一格電，放回最近的床
function grab(g, b) {
  const h = g.hero, bed = beds(g).reduce((a, m) => Math.abs(m.tx * TILE - h.x) < Math.abs(a.tx * TILE - h.x) ? m : a);
  hurtHero(g, midX(h));
  Object.assign(b, { state: 'lift', t: 0 });
  if (g.mode !== 'play') return;
  Object.assign(h, { x: bed.tx * TILE + 3, y: (bed.ty + 1) * TILE - h.h, vx: 0, vy: 0, stunT: 0.5, safeT: 2 });
  g.fade = 1;
  say(g, STORY.roll.grab, 1.8);
}

function answer(g) {
  g.roll = null;
  g.taken.add('roll');
  g.saveNow = true;
  setDoors(g);
  g.sounds.push('save');
  tell(g, 'talk', [...STORY.roll.answer, STORY.roll.slip], 'play');
}

// ---- 水脈：敲管子、大刷 ----

function knock(g, m) {
  if (g.echo > 0) return;
  g.sounds.push('knock');
  g.fx.push({ k: 'dust', x: m.tx * TILE + 8, y: m.ty * TILE - 6 });
  g.echo = g.brush ? 3.2 : 1.9; // 過一會兒，阿讓會敲回來
  const b = g.brush;
  if (b && b.state !== 'stuck') Object.assign(b, { next: 1 });
}

function hearEcho(g) {
  g.sounds.push('echo');
  if (g.room.id === 'tap' && !g.taken.has('knock')) {
    g.taken.add('knock');
    g.saveNow = true;
    setDoors(g);
    g.shake = 0.6;
    for (let x = 7; x <= 10; x++) g.fx.push({ k: 'burst', x: (g.room.x * CELL_W + x) * TILE + 8, y: (g.room.y * CELL_H + 15) * TILE + 8 });
    say(g, STORY.tap.reply, 5);
  }
  if (g.brush && g.brush.state !== 'stuck') g.brush.next = -1;
}

// 大刷只認聲音：右邊有人敲管子就往右衝，左邊阿讓一回，牠就掉頭往左衝。
// 助跑夠遠才撞得裂那面牆，所以要先把牠引到右邊去。
function updateBrush(g, b, dt) {
  const h = g.hero, wallX = (g.room.x * CELL_W + 9) * TILE;
  b.t -= dt;
  if (b.state === 'stuck') return;
  if (b.state === 'scrub') {
    if (!b.told && h.x < (g.room.x * CELL_W + 56) * TILE) { b.told = true; g.world.shut.add('G'); g.sounds.push('gate'); say(g, STORY.brush.enter, 4); }
    b.vx = 0;
    if (b.next) { b.dir = b.next; b.next = 0; b.state = 'wind'; b.t = 0.55; g.sounds.push('wind'); }
  } else if (b.state === 'wind') {
    if (b.t <= 0) { b.state = 'charge'; b.from = b.x; }
  } else if (b.state === 'charge') {
    b.vx = approach(b.vx, b.dir * (225 + b.hits * 20), 420 * dt);
    const hit = moveBox(b, b.vx * dt, 0, g.world);
    if (Math.floor(b.x / 14) !== Math.floor((b.x - b.vx * dt) / 14)) g.fx.push({ k: 'dust', x: b.dir > 0 ? b.x : b.x + b.w, y: b.y + b.h });
    if (hit.wall) {
      g.shake = 0.8;
      g.sounds.push('gate');
      b.vx = 0;
      b.state = 'dazed';
      b.t = 1;
      shakeLoose(g, 2 + b.hits);
      if (b.dir < 0 && Math.abs(b.from - b.x) > 200) {
        for (let i = 0; i < 4; i++) g.fx.push({ k: 'burst', x: wallX - 4, y: b.y + i * 11 });
        if (++b.hits === 3) return breakOut(g, b);
        say(g, STORY.brush.crack[b.hits - 1], 2.4);
      }
    }
  } else if (b.state === 'dazed' && b.t <= 0) b.state = 'scrub';
  if (overlap(h, { x: b.x + 4, y: b.y + 5, w: b.w - 8, h: b.h - 5 })) hurtHero(g, midX(b));
}

// 撞到牆會震下幾塊鏽，中間那塊對準你，站著不動會被砸到
function shakeLoose(g, n) {
  const top = (g.room.y * CELL_H + 4) * TILE + 2;
  for (let i = 0; i < n; i++) {
    const x = midX(g.hero) + (i - Math.floor(n / 2)) * 38;
    if (tileAt(g.world, Math.floor(x / TILE), Math.floor(top / TILE)) === '.') g.shots.push({ kind: 'drop', x: x - 4, y: top, w: 8, h: 8, vx: 0, vy: 0, g: 230, t: 5 });
  }
}

function breakOut(g, b) {
  g.taken.add('wall');
  g.saveNow = true;
  setDoors(g);
  g.world.shut.delete('G');
  b.state = 'stuck';
  g.shake = 1;
  g.sounds.push('break');
  say(g, STORY.brush.down, 5);
}

function meet(g) {
  g.taken.add('met');
  setDoors(g);
  g.saveNow = true;
  g.hero.vx = 0;
  g.act = 3;
  tell(g, 'talk', STORY.meet, 'end');
}

// ---- 死水段：水和二號幫浦 ----

function updateTide(g, dt) {
  if (g.room.look !== 'still') return;
  const was = g.world.flow;
  g.tide += dt;
  g.world.flow = g.taken.has('pump') || flowAt(g.tide);
  if (was === g.world.flow) return;
  g.sounds.push(was ? 'stop' : 'water');
  if (!was) return;
  if (g.pump) say(g, STORY.pump.off, 1.4);
  else if (!g.heard) { g.heard = true; say(g, STORY.pump.far, 4); }
}

// 敲牠的殼，牠以為有人來上班，會馬上再轉一輪
function wakePump(g) {
  g.sounds.push('clank');
  g.fx.push({ k: 'spark', x: midX(g.hero) + g.hero.face * 18, y: midY(g.hero) });
  if (g.world.flow || g.taken.has('pump')) return;
  g.tide = 0;
  g.pump.jetT = 0.7;
  say(g, STORY.pump.wake, 1.6);
}

const clockOf = p => ({ x: p.x - 7, y: p.y + 8, w: 18, h: 20 });

function updatePump(g, p, dt) {
  const h = g.hero;
  for (const j of g.jets) {
    j.t += dt;
    if (j.t > 0.6 && j.t < 1.1 && overlap(h, { x: j.x - 9, y: p.y + p.h - 62, w: 18, h: 62 })) hurtHero(g, j.x);
  }
  g.jets = g.jets.filter(j => j.t < 1.1);
  if (g.taken.has('pump')) return;
  if (!g.world.flow) { p.guard = false; return; }

  // 轉的時候會從地上噴蒸汽：一道在你腳下，一道守著鐘前面
  p.jetT -= dt;
  if (p.jetT <= 0) {
    p.jetT = 1.35 - p.hits * 0.15;
    g.jets.push({ x: midX(h), t: 0 }, { x: p.x - 26 - rand(g) * 60, t: 0 });
    g.sounds.push('hiss');
  }
  // 鏽掉光時鐘才露出來，要用衝刺撞，一輪只撞得到一次
  if (p.guard || h.dashT === 0 || !overlap(h, clockOf(p))) return;
  p.guard = true;
  p.hits++;
  Object.assign(h, { dashT: 0, vx: -h.face * 190, vy: -150, stunT: 0.2, safeT: 0.9, ground: false });
  g.stopT = 0.07;
  g.shake = 0.7;
  g.fx.push({ k: 'burst', x: p.x, y: p.y + 18 });
  g.sounds.push('break');
  if (p.hits < 3) {
    say(g, STORY.pump.hit[p.hits - 1], 1.8);
    g.tide = FLOW - 0.35;
    return;
  }
  g.taken.add('pump');
  g.saveNow = true;
  g.jets = [];
  setDoors(g);
  g.shake = 1;
  say(g, STORY.pump.done, 5);
}

// ---- 井底：阿讓和深閥 ----
// 他拉得越緊，鏽長得越快。撞開三個側溝的閘門，水有地方流，他才會鬆手。

const inBottom = ([x, y]) => roomAt(x * TILE, y * TILE)?.id === 'bottom';
const gatesOpen = g => g.broken.filter(inBottom).length;

function openGate(g, v) {
  const n = gatesOpen(g);
  g.world.level = 0;
  v.sealed = 0;
  g.saveNow = true;
  g.sounds.push('water');
  say(g, STORY.valve.open[n - 1], 4.5);
  if (n === 3) Object.assign(v, { state: 'look', t: 4 });
}

// 回傳 true 表示這一格玩家正拉著拉桿，不能動
function updateValve(g, v, inp, dt) {
  const h = g.hero;
  v.t -= dt;
  if (v.state === 'pull') {
    if (!v.told && h.x > (g.room.x * CELL_W + 9) * TILE) { v.told = true; g.sounds.push('stop'); say(g, STORY.valve.start, 4); }
    if (!v.told) return false;
    g.world.level += dt * 0.4 * (1 + gatesOpen(g) * 0.25);
    if (h.soft) hurtHero(g, midX(h) - h.face);
    // 整條路都封死的話，他會手滑一下，水沖掉鏽，讓玩家再試
    if (g.world.level > 6 && (v.sealed += dt) > 1.6) {
      g.world.level = 0;
      v.sealed = 0;
      g.shake = 0.5;
      g.sounds.push('water');
      hurtHero(g, midX(h) - h.face);
      if (g.mode === 'play') say(g, STORY.valve.slip, 3);
    }
  }
  if (v.state === 'look' && v.t <= 0 && h.ground) {
    v.state = 'swap';
    tell(g, 'talk', STORY.valve.ask, 'play');
    return true;
  }
  if (v.state !== 'hold') return false;

  // 拉著的時候阿讓唸值班簿，一頁一頁過。唸完最後一頁，沒有提示：要玩家自己放手
  const last = v.page === STORY.valve.book.length - 1;
  v.time += dt;
  if (!last && v.time > STORY.valve.book[v.page].length * 2.1 + 1) { v.page++; v.time = 0; g.sounds.push('swing'); }
  if (inp.up) return true;
  if (last && v.time > 1.5) letGo(g);
  else { v.state = 'swap'; v.time = 0; say(g, STORY.valve.early, 3); }
  return true;
}

function holdValve(g, m) {
  Object.assign(g.valve, { state: 'hold', time: 0 });
  g.near = null;
  Object.assign(g.hero, { x: m.tx * TILE + 3, vx: 0, vy: 0, face: 1, attackT: 0, swing: 0 });
  g.sounds.push('stop');
}

function letGo(g) {
  g.taken.add('valve');
  g.valve = null;
  g.saveNow = true;
  g.shake = 1;
  g.sounds.push('break');
  g.sounds.push('water');
  for (let i = 0; i < 14; i++) g.fx.push({ k: 'charge', x: midX(g.hero) + (i - 7) * 12, y: g.hero.y + 10 });
  tell(g, 'talk', STORY.valve.confess, 'play');
}

// ---- 逃水：從舊井筒跑回那扇門 ----
// 數字是每個房間水漲多快（像素/秒）。水淹過半個身體才會受傷，倒下就從這個房間的入口再來。
// 進了寢室燈就滅，不能衝刺也不能噴。

const FLEE = { gap: 24, mouth: 22, descent: 12, beds: 8, boiler: 10, passage: 7, kitchen: 7, stairs: 10, door: 0 };

function startFlee(g, room) {
  const h = g.hero;
  g.flee = null;
  h.out = false;
  if (!g.taken.has('act5') || g.taken.has('found') || !(room.id in FLEE)) return;
  if (room.id !== 'gap' && !g.taken.has('flee')) return;
  if (!g.taken.has('flee')) { g.taken.add('flee'); say(g, STORY.flee.start, 4); }
  if (room.id === 'beds' && !g.taken.has('out')) { g.taken.add('out'); say(g, STORY.flee.out, 5); g.sounds.push('stop'); }
  h.out = room.look === 'dorm' && room.id !== 'descent';
  g.respawn = { x: h.x, y: h.y, vy: Math.min(0, h.vy) }; // 從下面跳上來的，倒下再來也要有往上的力
  g.saveNow = true;
  g.flee = { y: (room.y + room.h) * CELL_H * TILE + 20, v: FLEE[room.id], knocks: 0, t: 0 };
}

function updateFlee(g, f, dt) {
  const h = g.hero;
  f.t += dt;
  f.y -= f.v * dt;
  if (g.room.id === 'door') {
    // 站在門前，水慢慢漲到腰
    f.y = (g.room.y * CELL_H + 15) * TILE - Math.min(13, 3 + f.t * 0.5);
    if (f.knocks >= 3 && f.t > 14 && !f.hinted) { f.hinted = true; say(g, STORY.flee.hint, 4); }
  } else if (h.y + h.h * 0.45 > f.y) hurtHero(g, midX(h) - h.face);
}

function knockDoor(g, f) {
  if (g.msg && f.knocks) return;
  g.sounds.push('knock');
  say(g, STORY.flee.knock[Math.min(f.knocks++, 2)], 2.6);
}

function playVoice(g) {
  g.sounds.push('clank');
  if (g.flee && g.room.id === 'door' && g.hero.x < (g.room.x * CELL_W + 9) * TILE) {
    return tell(g, 'talk', STORY.flee.voice, () => {
      g.taken.add('found');
      g.saveNow = true;
      g.flee = null;
      setDoors(g);
      Object.assign(g.hero, { x: (g.room.x * CELL_W + 9.5) * TILE, vx: 0, face: -1 }); // 讓開，水從旁邊衝出去
      g.shake = 1;
      g.sounds.push('gate');
      g.sounds.push('water');
      for (let i = 0; i < 16; i++) g.fx.push({ k: 'burst', x: (g.room.x * CELL_W + 5) * TILE + i * 3, y: (g.room.y * CELL_H + 14) * TILE - (i % 5) * 7 });
      tell(g, 'talk', STORY.flee.found, () => startDay(g, 1));
    });
  }
  if (g.day?.n === 3 && g.room.id === 'core') return tell(g, 'talk', STORY.speak, () => startDay(g, 7));
  say(g, STORY.roll.voice, 2);
}

// ---- 流十天 ----
// 第 1、7 天是夜班：三台抽水機會輪流卡停，敲一下就醒。第 3 天有人要來關閥。第 10 天回井口熄燈。

const NIGHT = { 1: { long: 45, every: 8 }, 7: { long: 55, every: 5.5 } };
const PATIENCE = 18; // 一台停超過這麼多秒，水就停一下
const machines = g => g.world.markers.filter(m => m.ch === 'y');

const newDay = (g, n) => ({ n, t: 0, wait: 3, pumps: machines(g).map(() => ({ stop: 0 })), hold: 0, state: '', helped: false });

function startDay(g, n) {
  const core = ROOMS.find(r => r.id === 'core'), h = g.hero;
  g.day = newDay(g, n);
  g.power = 1;
  Object.assign(h, { x: (core.x * CELL_W + (n === 3 ? 12 : 22)) * TILE, y: (core.y * CELL_H + 15) * TILE - h.h, vx: 0, vy: 0, face: 1, out: false, hp: h.maxHp, stunT: 0, dashT: 0 });
  g.safe = { x: h.x, y: h.y };
  g.respawn = { x: h.x, y: h.y };
  g.msg = null;
  enterRoom(g, core);
  g.saveNow = true;
  tell(g, n === 3 ? 'talk' : 'day', STORY.days[n], () => { if (n === 10) say(g, STORY.night.home, 5); });
}

// 回傳 true 表示小提掛在鉤子上，不能動
function updateDay(g, d, inp, dt) {
  if (d.state === 'hang') {
    d.hold = inp.cover ? d.hold + dt : 0;
    g.hero.covered = !!inp.cover;
    if (d.hold > 1.2) { d.state = 'dark'; d.t = 0; g.sounds.push('stop'); }
    return true;
  }
  if (d.state === 'dark') {
    d.t += dt;
    if (d.t > 2.2) {
      g.day = newDay(g, 11);
      g.saveNow = true;
      g.ending = 'out';
      g.act = 6;
      tell(g, 'out', STORY.out, 'end');
    }
    return true;
  }
  const night = NIGHT[d.n];
  if (!night) return false;
  d.t += dt;
  if ((d.wait -= dt) <= 0) {
    const running = d.pumps.filter(p => !p.stop);
    d.wait = night.every;
    if (running.length) {
      running[Math.floor(rand(g) * running.length)].stop = 0.01;
      g.sounds.push('stop');
      if (!g.msg) say(g, STORY.night.stall, 1.6);
    }
  }
  for (const p of d.pumps) {
    if (!p.stop) continue;
    p.stop += dt;
    // 第七天晚上，鎮上有人替你敲醒一台
    if (d.n === 7 && !d.helped && d.t > 26 && p.stop > 2.5) { d.helped = true; p.stop = 0; g.sounds.push('echo'); say(g, STORY.night.help, 5); }
    if (p.stop > PATIENCE) { p.stop = 0; d.t = Math.max(0, d.t - 12); g.shake = 0.6; g.sounds.push('gate'); say(g, STORY.night.slow, 3); }
  }
  if (d.t > night.long) tell(g, 'day', STORY.night.dawn, () => startDay(g, d.n === 1 ? 3 : 10));
  return false;
}

function wakeMachine(g, d, box) {
  machines(g).forEach((m, i) => {
    if (m.room !== g.room || !overlap(box, { x: m.tx * TILE - 12, y: m.ty * TILE - 26, w: 40, h: 42 })) return;
    g.hero.struck.add('pumps');
    g.sounds.push(d.pumps[i].stop ? 'break' : 'clank');
    g.fx.push({ k: d.pumps[i].stop ? 'burst' : 'spark', x: m.tx * TILE + 8, y: m.ty * TILE - 4 });
    d.pumps[i].stop = 0;
  });
}

// 總閥一直都可以關
function nearValve(g, d, inp, dt) {
  g.near = d.n === 3 ? 'B　讓阿沉把話講完' : '關上總閥（按住）';
  d.hold = inp.up ? d.hold + dt : 0;
  if (d.hold > 1.5) endShut(g);
}

function endShut(g) {
  g.ending = 'shut';
  g.act = 6;
  g.sounds.push('stop');
  tell(g, 'shut', STORY.shut, 'end');
}

function hang(g, m) {
  Object.assign(g.day, { state: 'hang', hold: 0 });
  Object.assign(g.hero, { x: m.tx * TILE + 3, y: (m.ty - 5) * TILE, vx: 0, vy: 0, face: 1, ground: true });
  g.near = 'V　熄燈（按住）';
  g.sounds.push('clank');
}
