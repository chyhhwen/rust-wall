// 讓電腦從頭玩到尾：用真的 update()，有敵人、會受傷、會倒下，一路打到結局。
// 用法：node tests/play.mjs [亂數種子]
import assert from 'node:assert/strict';
import { load } from './load.mjs';
import { search, step, inputs, copy } from './search.mjs';

const run = load('world', 'story', 'game');
const game = run('({ ROOMS, TILE, CELL_W, CELL_H, buildWorld, tileAt, roomAt, rustCluster, moveHero, newHero, touchesAcid, isSolid, flowAt, update, newGame, saveData, overlap, swingBox, midX, midY })');
const { TILE, update, midX, midY } = game;
const DT = 1 / 60;

// 角色要去的地方。room 是房間，ch 是地圖上的字，rust 是要撞開的鏽牆在哪一格。
const PLAN = [
  { room: 'rest', ch: 'S', use: true }, { room: 'rest', ch: 'N', use: true }, { room: 'basin', ch: 'N', use: true }, { room: 'shop', ch: 'N', use: true },
  { room: 'shop', ch: 'D' }, { room: 'shop', rust: true }, { room: 'gallery', ch: 'N', use: true }, { room: 'gallery', rust: true },
  { room: 'shaft', rust: true }, { room: 'tank', rust: true }, { room: 'tank', ch: 'N', use: true }, { room: 'tank', ch: 'H' }, { room: 'hall', ch: 'H' },
  { room: 'hall', rust: true }, { room: 'ante', ch: 'S', use: true }, { room: 'ante', ch: 'N', use: true }, { room: 'core', boss: true }, { room: 'core', ch: 'V', use: true },
  { room: 'door', ch: 'T', use: true }, { room: 'door', ch: 'W', use: true }, { room: 'door', ch: 'O', use: true }, { room: 'stairs', ch: 'C' }, { room: 'passage', ch: 'N', use: true, cover: true },
  { room: 'kitchen', ch: 'N', use: true, cover: true }, { room: 'kitchen', ch: 'H' }, { room: 'passage', pass: true, cover: true }, { room: 'stairs', pass: true, cover: true }, { room: 'boiler', ch: 'N', use: true }, { room: 'boiler', ch: 'S', use: true }, { room: 'boiler', rust: true },
  ...[0, 1, 2, 3, 4, 5, 6].map(bed => ({ room: 'beds', ch: 'R', bed, use: true, cover: true })), { room: 'descent', ch: 'L', final: true },
  { room: 'mouth', ch: 'N', use: true }, { room: 'crawl', pass: true }, { room: 'tap', ch: 'P', use: true }, { room: 'gut', ch: 'N', use: true }, { room: 'gut', ch: 'H' },
  { room: 'camp', ch: 'S', use: true }, { room: 'camp', ch: 'N', use: true }, { room: 'brush', sweep: true }, { room: 'brush', ch: 'A', final: true },
  { room: 'sluice', pass: true }, { room: 'post', ch: 'N', use: true }, { room: 'canal', pass: true, spot: [10, 14] }, { room: 'canal', ch: 'H' }, { room: 'lock', ch: 'S', use: true }, { room: 'lock', ch: 'N', use: true },
  { room: 'pump', clock: true }, { room: 'spill', ch: 'L', final: true },
  { room: 'clear', pass: true, spot: [18, 14] }, { room: 'stone', ch: 'S', use: true }, { room: 'stone', ch: 'N', use: true }, { room: 'bottom', gates: true }, { room: 'bottom', ch: 'j' },
  { room: 'rise', ch: 'H' }, { room: 'rise', ch: '!', final: true },
  ...['gap', 'mouth', 'descent', 'beds', 'passage', 'stairs'].map(room => ({ room, pass: true })), { room: 'door', ch: 'O' }, { room: 'door', knock: true },
  { room: 'core', night: 1 }, { room: 'core', crowd: true }, { room: 'core', night: 7 }, { room: 'well', ch: 'h' }, { room: 'well', hang: true },
];

export function play(seed, log = () => {}) {
  let g = game.newGame();
  g.seed = seed;
  let frames = 0, hits = 0, hp = g.hero.hp, saves = 0;
  const tick = held => {
    update(g, held, DT);
    frames++;
    if (g.hero.hp < hp) hits++;
    hp = g.hero.hp;
    if (g.saveNow) { g.saveNow = false; saves++; }
    g.fx.length = g.sounds.length = 0;
    assert.ok(Number.isFinite(g.hero.x + g.hero.y), '角色位置壞掉');
    assert.ok(frames < 60 * 60 * 20, '超過 20 分鐘還沒走完：' + g.room.name);
  };
  const press = (k, cover) => { tick({ cover }); tick({ cover, [k]: true }); tick({ cover }); };
  const close = () => { while (g.mode !== 'play') { for (let i = 0; i < 60 && g.mode !== 'play'; i++) tick({}); if (g.mode !== 'play') press('jump'); } };

  const threat = () => g.foes.find(f => Math.abs(midX(f) - midX(g.hero)) < 36 && Math.abs(midY(f) - midY(g.hero)) < 20);
  const fight = f => {
    const dx = midX(f) - midX(g.hero), dir = dx > 0;
    if (Math.sign(dx) !== g.hero.face) tick({ right: dir, left: !dir });
    tick({ attack: true });
    for (let i = 0; i < 9 && g.mode === 'play'; i++) tick(Math.abs(dx) < 15 ? { left: dir, right: !dir } : {});
  };

  const bedsOf = () => g.world.markers.filter(m => m.ch === 'R');
  const used = (leg, mark) => leg.ch === 'R' ? g.taken.has(mark.tx + ',' + mark.ty) : leg.ch === 'T' ? g.taken.has('lever') : leg.ch === 'P' ? g.taken.has('knock') : leg.ch === 'O' ? g.doorOpen : leg.ch === 'W' ? g.mode === 'tell' : leg.ch === 'N' ? g.taken.has(mark.tx + ',' + mark.ty) : leg.ch === 'V' ? g.done : g.respawn && game.roomAt(g.respawn.x, g.respawn.y).id === leg.room;

  function walk(leg) {
    const room = game.ROOMS.find(r => r.id === leg.room);
    const mark = g.world.markers.find(m => m.room === room && m.ch === leg.ch && (leg.bed === undefined || bedsOf()[leg.bed] === m) && (leg.tx === undefined || leg.tx === m.tx));
    const wall = g.world.grid.flatMap((row, y) => row.map((c, x) => [c, x, y])).filter(([c, x, y]) => c === 'X' && game.roomAt(x * TILE, y * TILE) === room);
    const near = h => leg.ch === '!' ? h.ground && Math.abs(mark.tx * TILE + 8 - h.x - 5) < 16 && Math.abs(mark.ty * TILE + 8 - h.y - 9) < 18 : leg.ch === 'A' ? h.x < (room.x * 30 + 6) * TILE && h.y > room.y * 17 * TILE : leg.pass ? h.ground && game.roomAt(h.x + 5, h.y + 9) === room : leg.final ? game.roomAt(h.x + 5, h.y + 9) === room : mark && h.ground && Math.abs(mark.tx * TILE + 8 - h.x - 5) < 12 && Math.abs(mark.ty * TILE + 8 - h.y - 9) < 18;
    const goal = (h, rust) => leg.rust ? !!rust && game.roomAt(rust[0] * TILE, rust[1] * TILE) === room : near(h);
    const finished = () => leg.stop?.() || (leg.pass ? near(g.hero) : leg.final ? g.taken.has({ brush: 'met', descent: 'act2', spill: 'act4', rise: 'act5' }[leg.room]) : leg.rust ? g.broken.some(([x, y]) => game.roomAt(x * TILE, y * TILE) === room) : ('DHCj'.includes(leg.ch) && g.taken.has(mark.tx + ',' + mark.ty)) || (g.hero.ground && near(g.hero)));
    assert.ok(!leg.rust || wall.length || finished(), room.name + ' 沒有鏽牆');
    while (!finished()) {
      if (g.mode !== 'play') { for (let i = 0; i < 100 && g.mode === 'dead'; i++) tick({}); close(); continue; }
      if (g.hero.stunT > 0 || g.stopT > 0) { tick({}); continue; }
      const from = { ...copy(g.hero), held: !!g.prev.jump, covered: !!leg.cover && g.hero.hasShade, keepCovered: !!leg.cover && g.hero.hasShade, tide: g.taken.has('met') && !g.taken.has('pump') ? g.tide : undefined };
      const spot = (leg.spot && { tx: room.x * 30 + leg.spot[0], ty: room.y * 17 + leg.spot[1] }) ?? mark ?? (wall[0] && { tx: wall[0][1], ty: wall[0][2] }) ?? { tx: (room.x + room.w / 2) * 30, ty: room.y * 17 + 13 };
      const toward = { x: spot.tx * TILE, y: spot.ty * TILE };
      const { path } = search(game, from, g.world, { goal, toward });
      assert.ok(path, `${room.name}：從 ${g.hero.x | 0},${g.hero.y | 0} 走不到`);
      follow: for (const a of path) {
        const f = threat();
        if (f && g.hero.ground) { fight(f); break; }
        const want = step(game, { ...from, ...copy(g.hero), covered: from.covered, tide: from.tide === undefined ? undefined : g.tide, held: !!g.prev.jump }, a, g.world);
        for (let i = 0; i < 6; i++) {
          tick({ ...inputs(a, i), cover: leg.cover || a.cover, attack: !!threat() && i % 2 === 0 });
          if (g.mode !== 'play' || g.hero.stunT > 0 || finished()) break follow;
          if (g.stopT > 0) { while (g.stopT > 0) tick({ ...inputs(a, 1) }); }
        }
        if (want && !want.rust && Math.hypot(want.hero.x - g.hero.x, want.hero.y - g.hero.y) > 1) break;
      }
    }
    if (leg.final) return;
    close();
    if (leg.bed === 6) {
      // 七號的鈴壞了：等點名機過來問，再放錄音
      for (let i = 0; i < 60 * 20 && !g.taken.has('roll'); i++) tick({ cover: true, voice: i % 30 === 0 });
      assert.ok(g.taken.has('roll'), '點名機不開門');
      return close();
    }
    if (!leg.use) return;
    while (!used(leg, mark)) {
      press('up', leg.cover);
      if (leg.ch === 'R' && !used(leg, mark)) return walk(leg);
    }
    if (leg.ch !== 'V') close();
  }

  // 打頭目：保持距離等牠出招，躲過去，停下來的時候上去敲
  function boss() {
    let tries = 0;
    while (!g.bossDead) {
      assert.ok(++tries < 60, '打不贏頭目');
      if (g.room.id !== 'core') walk({ room: 'ante', ch: 'S', use: true });
      while (g.room.id !== 'core' && g.mode === 'play') tick({ right: true });
      while (!g.bossDead && g.mode === 'play') {
        const b = g.boss, h = g.hero, dx = midX(b) - midX(h), d = Math.abs(dx), to = { left: dx < 0, right: dx > 0 }, off = { left: dx > 0, right: dx < 0 };
        const wave = g.shots.find(s => overlapSoon(h, s));
        if (b.state === 'sleep') tick({ right: true });
        else if (b.state === 'charge' && d < 75 && Math.sign(b.vx) === -Math.sign(dx)) tick({ ...to, dash: !g.prev.dash });
        else if (wave && h.ground) { for (let i = 0; i < 16 && g.mode === 'play'; i++) tick({ jump: true }); }
        else if (b.state === 'slam' && d < 60) tick({ ...off, dash: !g.prev.dash });
        else if (b.state === 'rest' || b.state === 'wake' || (b.state === 'wind' && b.t > 0.35)) {
          if (d > 44) tick(to);
          else if (d < 36) tick(off);
          else tick({ ...(h.face === Math.sign(dx) ? {} : to), attack: !g.prev.attack });
        } else if (b.state === 'wind' && d < 110) tick(off);
        else tick({});
      }
      for (let i = 0; i < 100 && g.mode === 'dead'; i++) tick({});
    }
  }
  // 井底：一個一個撞開閘門，再替阿讓拉住拉桿，唸完就放手
  function openGates() {
    const room = game.ROOMS.find(r => r.id === 'bottom'), at = x => (room.x * 30 + x) * TILE;
    const count = () => g.broken.filter(([x, y]) => game.roomAt(x * TILE, y * TILE) === room).length;
    let tries = 0;
    while (count() < 3) {
      assert.ok(++tries < 400, '開不完閘門');
      if (g.mode === 'dead') { tick({}); tries--; continue; }
      if (g.room !== room) { walk({ room: 'stone', ch: 'S', use: true }); while (g.room !== room && g.mode === 'play') tick({ right: true }); continue; }
      if (g.hero.stunT > 0 || g.stopT > 0) { tick({}); tries--; continue; }
      const walls = g.world.grid.flatMap((row, y) => row.map((c, x) => [c, x, y])).filter(([c, x, y]) => c === 'X' && game.roomAt(x * TILE, y * TILE) === room);
      const [, tx, ty] = walls.reduce((a, b) => Math.abs(b[1] * TILE - g.hero.x) < Math.abs(a[1] * TILE - g.hero.x) ? b : a);
      const before = count(), level = g.world.level, from = { ...copy(g.hero), held: !!g.prev.jump, level, levelRate: 0.4 * (1 + before * 0.25) };
      const { path } = search(game, from, g.world, { toward: { x: tx * TILE, y: ty * TILE }, limit: 60000, goal: (h, rust) => !!rust });
      g.world.level = level;
      if (!path) { for (let i = 0; i < 30; i++) tick({}); continue; }
      for (const a of path) {
        for (let i = 0; i < 6; i++) tick(inputs(a, i));
        if (count() > before || g.mode !== 'play' || g.hero.stunT > 0) break;
      }
    }
    while (g.valve.state === 'look' || g.mode === 'tell') { if (g.mode === 'tell') close(); else tick({}); }
    for (let i = 0; i < 2000 && Math.abs(g.hero.x - at(30)) > 5; i++) tick({ left: g.hero.x > at(30), right: g.hero.x < at(30) });
    for (let i = 0; i < 60; i++) tick({ up: true });
    tick({});
    assert.ok(!g.taken.has('valve'), '還沒唸完就放手，不該算');
    for (let i = 0; i < 60 * 20; i++) tick({ up: true });
    assert.equal(g.valve.page, 2);
    tick({});
    assert.ok(g.taken.has('valve'), '放手了卻沒有反應');
    close();
  }
  // 那扇門：敲三次都不開，等提示出來，放錄音
  function knockDoor() {
    for (let k = 0; k < 3; k++) { press('up'); for (let i = 0; i < 180; i++) tick({}); }
    for (let i = 0; i < 60 * 15 && !g.flee.hinted; i++) tick({});
    assert.ok(g.flee.hinted && g.world.shut.has('K'), '門太早開，或沒有提示');
    press('voice');
    assert.equal(g.pages.length, 7);
    close();
    assert.ok(g.taken.has('found') && !g.world.shut.has('K') && g.day.n === 1 && !g.hero.out);
  }
  let slow = 0;
  // 夜班：哪一台停了就過去敲
  function night(n) {
    const stop = () => g.day.n !== n || g.mode === 'tell', ys = g.world.markers.filter(m => m.ch === 'y');
    assert.equal(g.day.n, n);
    while (!stop()) {
      const pumps = g.day.pumps, worst = pumps.reduce((a, p, i) => p.stop > (pumps[a]?.stop ?? 0) ? i : a, -1);
      if (worst < 0) { tick({}); continue; }
      const m = ys[worst], before = g.day.t;
      walk({ room: m.room.id, ch: 'y', tx: m.tx, stop });
      for (let i = 0; i < 40 && !stop() && pumps[worst].stop; i++) tick({ attack: !g.prev.attack });
      if (g.day.t < before) slow++;
    }
    while (g.day.n === n) { for (let i = 0; i < 30; i++) tick({}); press('jump'); }
    close();
  }
  // 第三天：先走開看「關上」，回來再放錄音
  function crowd() {
    assert.equal(g.day.n, 3);
    for (let i = 0; i < 600 && g.mode === 'play'; i++) tick({ left: true });
    assert.equal(g.ending, 'shut', '走開了卻沒有人關閥');
    while (g.mode === 'tell') { for (let i = 0; i < 30; i++) tick({}); press('jump'); }
    assert.equal(g.mode, 'end');
    close();
    assert.ok(g.day.n === 3 && g.room.id === 'core');
    press('voice');
    close();
  }
  // 第十天：跳上鉤子，按住遮燈
  function hang() {
    assert.equal(g.day.n, 10);
    press('up');
    for (let i = 0; i < 40; i++) tick({ cover: true });
    tick({});
    assert.equal(g.day.state, 'hang', '太早放開，不該熄');
    for (let i = 0; i < 90; i++) tick({ cover: true });
    for (let i = 0; i < 180 && g.mode === 'play'; i++) tick({});
    assert.equal(g.scene, 'out');
    const again = game.newGame(JSON.parse(JSON.stringify(game.saveData(g))));
    for (let i = 0; i < 60; i++) update(again, {}, DT);
    assert.ok(again.mode === 'play' && again.day.n === 11, '看完結局的存檔讀不回來');
  }
  // 二號幫浦：水停就敲牠的殼，水一流鐘露出來，跳起來衝過去撞
  function breakClock() {
    let tries = 0;
    while (!g.taken.has('pump')) {
      assert.ok(++tries < 60 * 60 * 5, '拆不掉鐘');
      if (g.mode === 'dead') { tick({}); continue; }
      if (g.room.id !== 'pump') { walk({ room: 'lock', ch: 'S', use: true }); while (g.room.id !== 'pump' && g.mode === 'play') tick({ right: true }); continue; }
      const h = g.hero, p = g.pump, gap = p.x - h.x - h.w, jet = g.jets.find(j => Math.abs(j.x - midX(h)) < 20 && j.t < 1.1);
      if (h.stunT > 0) tick({});
      else if (!h.ground) tick({ jump: h.vy < 0, right: gap > 0, dash: h.y < p.y + 24 && gap > 0 && gap < 60 && !g.prev.dash });
      else if (jet) tick({ left: midX(h) <= jet.x && h.x > p.x - 300, right: midX(h) > jet.x || h.x <= p.x - 300 });
      else if (!g.world.flow) tick(gap > 14 ? { right: true } : gap < -4 ? { left: true } : { right: h.face < 0, attack: !g.prev.attack });
      else if (p.guard || gap < 34) tick({ left: true });
      else if (gap > 58) tick({ right: true });
      else tick(h.face < 0 ? { right: true } : { jump: !g.prev.jump, right: true });
    }
    for (let i = 0; i < 60; i++) tick({});
  }
  // 大刷：敲右邊的管子把牠引過來，自己跳到平台上，等阿讓一回，牠就衝去撞牆
  function sweep() {
    const at = x => (game.ROOMS.find(r => r.id === 'brush').x * 30 + x) * TILE;
    const go = x => { for (let i = 0; i < 600 && Math.abs(g.hero.x - x) > 3 && g.mode === 'play'; i++) tick({ left: g.hero.x > x, right: g.hero.x < x }); };
    let tries = 0;
    while (!g.taken.has('wall')) {
      assert.ok(++tries < 40, '引不動大刷');
      if (g.room.id !== 'brush') { walk({ room: 'camp', ch: 'S', use: true }); while (g.room.id !== 'brush' && g.mode === 'play') tick({ left: true }); }
      go(at(52));
      press('up');
      go(at(50));
      for (let i = 0; i < 30 && g.mode === 'play'; i++) tick({ jump: true, left: g.hero.x > at(47) });
      for (let i = 0; i < 60 * 9 && g.mode === 'play' && !(g.brush.state === 'scrub' && g.brush.x < at(20) && i > 200); i++) {
        const over = g.shots.find(s => s.vy > 0 && s.y < g.hero.y && Math.abs(midX(s) - midX(g.hero)) < 13);
        tick(over ? { left: midX(g.hero) <= midX(over) && g.hero.x > at(45), right: midX(g.hero) > midX(over) || g.hero.x <= at(45) } : {});
      }
      for (let i = 0; i < 100 && g.mode === 'dead'; i++) tick({});
    }
    for (let i = 0; i < 60; i++) tick({});
  }
  const overlapSoon = (h, s) => s.kind === 'wave' && Math.sign(s.vx) === Math.sign(midX(h) - midX(s)) && Math.abs(midX(s) - midX(h)) < 34;

  assert.equal(g.mode, 'tell', '沒有開頭');
  close();
  for (const leg of PLAN) {
    const t = g.time, before = hits;
    if (leg.boss) boss(); else if (leg.sweep) sweep(); else if (leg.clock) breakClock(); else if (leg.gates) openGates(); else if (leg.knock) knockDoor(); else if (leg.night) night(leg.night); else if (leg.crowd) crowd(); else if (leg.hang) hang(); else walk(leg);
    log(`${(g.time / 60).toFixed(1)} 分　${game.ROOMS.find(r => r.id === leg.room).name} ${leg.boss ? '頭目' : leg.sweep ? '大刷' : leg.clock ? '拆鐘' : leg.gates ? '開閘門、拉拉桿' : leg.knock ? '敲門、放錄音' : leg.night ? `第 ${leg.night} 晚` : leg.crowd ? '第三天' : leg.hang ? '熄燈' : leg.rust ? '鏽牆' : leg.pass ? '路過' : leg.ch + (leg.bed + 1 || '')}　花 ${(g.time - t).toFixed(0)} 秒，受傷 ${hits - before} 次`);
    // 每一段都存檔再讀回來，順便確認存檔有用
    if (leg.use && leg.ch === 'S') {
      const again = game.newGame(JSON.parse(JSON.stringify(game.saveData(g))));
      assert.deepEqual(JSON.parse(JSON.stringify(game.saveData(again))).broken, game.saveData(g).broken);
      assert.equal(again.room.id, leg.room);
      again.seed = g.seed;
      g = again;
      hp = g.hero.hp;
    }
  }
  while (g.mode === 'tell') { for (let i = 0; i < 30; i++) tick({}); press('jump'); }
  assert.ok(g.act === 6 && g.ending === 'out');
  assert.ok(g.done && g.mode === 'end', '沒有走到結局');
  assert.equal(g.seen.size, 49, '有地方沒走過');
  assert.equal(g.hero.maxHp, 11);
  assert.ok(g.world.markers.filter(m => m.ch === 'N').every(m => g.taken.has(m.tx + ',' + m.ty)), '有巡檢卡沒看到');
  return { slow, seconds: g.time, hits, deaths: g.deaths, saves };
}

const seed = Number(process.argv[2] ?? 7);
const r = play(seed, console.log);
console.log(`種子 ${seed}：走到結局，${(r.seconds / 60).toFixed(1)} 分鐘，受傷 ${r.hits} 次，倒下 ${r.deaths} 次，夜班水停 ${r.slow} 次`);
