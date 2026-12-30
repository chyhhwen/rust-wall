// 地圖檢查：開口有沒有對齊、沒有推進器時該擋的有沒有擋住、拿到後是不是全都到得了、會不會卡死。
import assert from 'node:assert/strict';
import { load } from './load.mjs';
import { search } from './search.mjs';

const run = load('world', 'story', 'game');
const game = run('({ ROOMS, TILE, CELL_W, CELL_H, buildWorld, tileAt, roomAt, rustCluster, moveHero, newHero, touchesAcid, isSolid, flowAt, HERO })');
const { ROOMS, TILE, CELL_W, CELL_H } = game;

for (const r of ROOMS) {
  assert.equal(r.rows.length, r.h * CELL_H, `${r.name} 行數不對`);
  r.rows.forEach((row, i) => assert.equal(row.length, r.w * CELL_W, `${r.name} 第 ${i} 行長度不對`));
}

// 房間邊緣的開口，外面一定要是另一個房間的開口
const world = game.buildWorld();
const open = (x, y) => game.tileAt(world, x, y) !== '#';
for (const r of ROOMS) {
  const x0 = r.x * CELL_W, y0 = r.y * CELL_H, x1 = x0 + r.w * CELL_W - 1, y1 = y0 + r.h * CELL_H - 1;
  const pair = (x, y, dx, dy) => assert.ok(!open(x, y) || y + dy < 0 || open(x + dx, y + dy), `${r.name} 的開口 ${x - x0},${y - y0} 沒接到隔壁`);
  for (let y = y0; y <= y1; y++) { pair(x0, y, -1, 0); pair(x1, y, 1, 0); }
  for (let x = x0; x <= x1; x++) { pair(x, y0, 0, -1); pair(x, y1, 0, 1); }
}
console.log('開口都有對齊');

// 每張巡檢卡都要有文字，而且放得進畫面
const story = run('STORY');
assert.deepEqual(world.markers.filter(m => m.ch === 'N').map(m => m.room.id).sort(), Object.keys(story.cards).sort(), '巡檢卡和文字對不起來');
const fits = (pages, max) => pages.forEach(p => assert.ok(p.length <= 4 && p.every(s => s.length <= max), '這頁放不下：' + p[0]));
fits(Object.values(story.cards), 22);
fits([...story.intro, ...story.ending, ...story.descent, ...story.spill, ...story.rise, ...Object.values(story.days).flat(), ...story.night.dawn, ...story.shut, ...story.out], 28);
fits([...story.flee.voice, ...story.flee.found, ...story.speak, ...story.days[3]], 24);
fits(story.valve.book, 20);
fits([...story.valve.ask, ...story.valve.confess], 24);
fits([...Object.values(story.looks), ...story.door.shut, ...story.meet, ...story.roll.answer, story.roll.slip], 24);

const name = m => m.room.name + ' ' + m.ch;
const things = world.markers.filter(m => 'SDHBVNCTOWRPAEvj!'.includes(m.ch));
const at = m => ({ x: m.tx * TILE + 3, y: (m.ty + 1) * TILE - 18 });

// 從某處出發，到得了哪些東西、撞得到哪些鏽牆
function flood(from, hasDash, w) {
  const h = game.newHero(from.x, from.y);
  h.hasDash = h.hasShade = hasDash;
  const got = new Set();
  let rust = 0;
  const { states } = search(game, h, w, {
    visit: n => {
      for (const m of things) if (Math.abs(m.tx * TILE + 8 - n.x - 5) <= 18 && Math.abs(m.ty * TILE + 8 - n.y - 9) <= 20) got.add(name(m) + m.tx);
    },
    openRust: hasDash,
    onRust: ([x, y]) => {
      const wall = game.rustCluster(w, x, y);
      if (wall.length) rust++;
      for (const [cx, cy] of wall) w.grid[cy][cx] = '.';
    },
  });
  return { got, rust, states };
}

// 每個房間往回走一步會到哪裡。從每樣東西出發，一間一間走回井口，走不通就是會卡死。
const BACK = {
  hall: 'well', shaft: 'hall', ante: 'hall', core: 'ante', rest: 'shaft', tank: 'shaft', basin: 'shaft', shop: 'basin', gallery: 'shaft',
  door: 'core', stairs: 'door', passage: 'stairs', kitchen: 'passage', boiler: 'stairs', beds: 'boiler', descent: 'beds',
  mouth: 'descent', crawl: 'mouth', tap: 'crawl', gut: 'tap', camp: 'gut', brush: 'camp',
  sluice: 'brush', post: 'sluice', canal: 'post', lock: 'canal', pump: 'lock', spill: 'pump', clear: 'spill', stone: 'clear', bottom: 'stone', rise: 'bottom',
};
const middle = id => { const r = ROOMS.find(q => q.id === id); return { x: (r.x + r.w / 2) * CELL_W * TILE, y: (r.y + r.h - 0.2) * CELL_H * TILE }; };
function backHome(m, hasDash, w, done) {
  let h = game.newHero(at(m).x, at(m).y), room = m.room.id;
  h.hasDash = h.hasShade = hasDash;
  h.hasBoost = room === 'rise';
  while (room !== 'well') {
    const to = BACK[room];
    const { path, hero } = search(game, h, w, { toward: middle(to), goal: n => n.ground && game.roomAt(n.x + 5, n.y + 9)?.id === to });
    assert.ok(path, `${name(m)} 會卡死：從 ${room} 回不了 ${to}`);
    if (done.has(room + to)) return;
    done.add(room + to);
    h = hero;
    room = to;
  }
}

const begin = at(world.markers.find(m => m.ch === '@'));
const plain = flood(begin, false, world);
console.log(`沒有推進器：試了 ${plain.states} 種狀態，到得了`, [...plain.got].join('、'));
assert.deepEqual([...plain.got].sort(), things.filter(m => m.ch === 'D' || m.room.id === 'rest' || (m.ch === 'N' && ['basin', 'shop'].includes(m.room.id))).map(m => name(m) + m.tx).sort(), '沒有推進器時，到得了的地方不對');

const walked = new Set();
for (const m of things.filter(m => plain.got.has(name(m) + m.tx))) backHome(m, false, world, walked);

// 拿到推進器以後，邊走邊撞開鏽牆
const opened = game.buildWorld();
opened.shut = new Set(['u']); // 夾層的井蓋要到最後一段才開，那一段在 flee.mjs 查
opened.clean = true; // 幫浦修好以後，水一直流
const full = flood(begin, true, opened);
console.log(`有推進器：${full.states} 種狀態，到得了 ${full.got.size} 樣東西，撞開 ${full.rust} 面鏽牆`);
// 舊井筒要會往上噴才上得去
const needBoost = things.filter(m => m.room.id === 'rise');
assert.ok(needBoost.every(m => !full.got.has(name(m) + m.tx)), '不會往上噴也上得了舊井筒');
const top = ROOMS.find(r => r.id === 'rise'), climb = game.newHero((top.x * CELL_W + 6) * TILE, (top.y * CELL_H + 32) * TILE - 18);
Object.assign(climb, { hasDash: true, hasShade: true, hasBoost: true });
for (const m of needBoost) {
  const goal = n => n.ground && Math.abs(n.x + 5 - m.tx * TILE - 8) < 18 && Math.abs(n.y + 9 - m.ty * TILE - 8) < 20;
  if (search(game, climb, opened, { toward: at(m), goal }).path) full.got.add(name(m) + m.tx);
}
assert.equal(full.got.size, things.length, '有東西拿不到：' + things.map(m => name(m) + m.tx).filter(n => !full.got.has(n)));
assert.ok(!opened.grid.flat().includes('X'), '有鏽牆撞不開');
const walkedDash = new Set();
for (const m of things) backHome(m, true, opened, walkedDash);
// 幫浦還沒修好的時候，水流一陣停一陣：也要走得到幫浦、拿得到東西、回得了頭
const tidal = game.buildWorld();
for (const c of ['J', 'Z', 'U', 'K', 'Y']) tidal.shut.delete(c);
const sluice = ROOMS.find(r => r.id === 'sluice');
let walker = game.newHero((sluice.x * CELL_W + 27) * TILE, (sluice.y * CELL_H + 15) * TILE - 18);
Object.assign(walker, { hasDash: true, hasShade: true, tide: 0 });
const canal = things.find(m => m.room.id === 'canal'), stop = (label, near, goal) => {
  const { path, hero } = search(game, walker, tidal, { toward: near, goal });
  assert.ok(path, '幫浦修好前走不到：' + label);
  walker = hero;
};
const inRoom = (id, x, y) => [id, x === undefined ? middle(id) : { x: (ROOMS.find(r => r.id === id).x * CELL_W + x) * TILE, y: (ROOMS.find(r => r.id === id).y * CELL_H + y) * TILE }, n => n.ground && game.roomAt(n.x + 5, n.y + 9)?.id === id];
stop(...inRoom('post'));
stop(...inRoom('canal', 10, 14));
stop('死水渠的電瓶', at(canal), n => Math.abs(n.x - at(canal).x) < 12 && Math.abs(n.y - at(canal).y) < 14);
stop(...inRoom('pump'));
stop(...inRoom('canal'));
stop(...inRoom('post', 10, 14));
stop(...inRoom('sluice'));
console.log('全部拿得到，也都回得了起點');
