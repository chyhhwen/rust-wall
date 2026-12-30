// 用遊戲自己的 moveHero 去試所有走法，看角色到得了哪裡、怎麼走過去。
const FRAMES = 6, DT = 1 / 60;
const ACTIONS = [];
for (const dir of [1, -1, 0]) {
  for (const jump of [false, true]) for (const dash of [false, true]) ACTIONS.push({ dir, jump, dash, down: false });
}
ACTIONS.push({ dir: 0, jump: false, dash: false, down: true });
// 水脈有鏽蟲，同樣的動作要多試一遍遮著燈的
const COVERED = ACTIONS.map(a => ({ ...a, cover: true }));
const BOTH = [...ACTIONS, ...COVERED];
// 拿到第二組推進器以後，還可以往上噴
const BOOST = [1, -1, 0].map(dir => ({ dir, jump: false, dash: true, up: true, down: false }));

// 把狀態壓成一個整數，比字串快很多
const key = h => {
  let k = (h.x >> 3) * 256 + (h.y >> 3);
  k = k * 8 + Math.round(h.vx / 100) + 3;
  k = k * 16 + Math.round(h.vy / 110) + 6;
  k = k * 32 + (h.ground ? 1 : 0) + (h.airDash ? 2 : 0) + (h.dashT > 0 ? 4 : 0) + (h.dashCd > 0 ? 8 : 0) + (h.held ? 16 : 0);
  return k * 8 + (h.dashT > 0 && h.face > 0 ? 1 : 0) + (h.covered ? 2 : 0) + (h.soft ? 4 : 0) + (h.tide === undefined ? 0 : Math.floor(h.tide % 8 * 2) * 2 ** 40) + (h.level === undefined ? 0 : Math.floor(h.level * 2) * 2 ** 46);
};

export const copy = h => ({ ...h });

export function inputs(a, i) {
  return { left: a.dir < 0, right: a.dir > 0, jump: a.jump, dash: a.dash && i === 0, down: a.down, cover: a.cover, up: !!a.up && i === 0 };
}

// 走一步（6 格畫面）。掉進酸水回傳 null。
export function step(game, h, a, world, onRust) {
  const n = copy(h);
  for (let i = 0; i < FRAMES; i++) {
    const inp = inputs(a, i);
    inp.jumpP = inp.jump && !n.held;
    inp.dashP = inp.dash;
    n.held = inp.jump;
    n.covered = !!a.cover || !!n.keepCovered;
    const room = game.roomAt(n.x + 5, n.y + 9);
    // 死水段的水會流會停，要跟著時間走
    if (n.tide !== undefined && room?.look === 'still') { n.tide += DT; world.flow = game.flowAt(n.tide); }
    if (n.level !== undefined) world.level = n.level += n.levelRate * DT; // 井底的鏽一直在長
    const ev = game.moveHero(n, inp, world, DT);
    const now = game.roomAt(n.x + 5, n.y + 9);
    if (now && room && now.y < room.y && n.vy < 0) n.vy = Math.min(n.vy, -250);
    if (ev.rust) { onRust?.(ev.rust, n); return { hero: n, rust: ev.rust }; }
    if (game.touchesAcid(n, world)) return null;
  }
  return { hero: n };
}

// 小的先出來的佇列，給有目的地的搜尋用
function heap() {
  const a = [];
  return {
    get size() { return a.length; },
    push(cost, id) {
      let i = a.push([cost, id]) - 1;
      for (let p = (i - 1) >> 1; i > 0 && a[p][0] > a[i][0]; i = p, p = (i - 1) >> 1) [a[p], a[i]] = [a[i], a[p]];
    },
    pop() {
      const top = a[0], last = a.pop();
      if (a.length) {
        a[0] = last;
        for (let i = 0, c; (c = 2 * i + 1) < a.length; i = c) {
          if (c + 1 < a.length && a[c + 1][0] < a[c][0]) c++;
          if (a[i][0] <= a[c][0]) break;
          [a[i], a[c]] = [a[c], a[i]];
        }
      }
      return top[1];
    },
  };
}

// toward 是目的地的座標：給了就先試離它近的走法，快很多，但不保證是最短的路。
// goal(h, rust) 回傳 true 就停，給出一路上的動作；沒給 goal 就把到得了的地方全走一遍。
export function search(game, from, world, { goal, visit, onRust, openRust, allow, toward, limit = 3e6 } = {}) {
  const start = copy(from);
  start.held ??= false;
  const nodes = [{ h: start, parent: -1, a: null, depth: 0 }], seen = new Set([key(start)]);
  const queue = toward && heap(), cost = (h, depth) => depth * 4 + 2 * (Math.abs(h.x - toward.x) + Math.abs(h.y - toward.y));
  queue?.push(0, 0);
  for (let next = 0; next < limit && (queue ? queue.size : next < nodes.length); next++) {
    const i = queue ? queue.pop() : next;
    const node = nodes[i];
    const h = node.h;
    visit?.(h);
    const usual = h.hasShade && game.roomAt(h.x + 5, h.y + 9)?.look === 'vein' ? BOTH : ACTIONS;
    for (const a of h.hasBoost ? [...usual, ...BOOST] : usual) {
      if (a.dash && !h.hasDash) continue;
      const r = step(game, h, a, world, onRust);
      if (!r) continue;
      if (allow && !allow(r.hero)) continue;
      const hit = goal?.(r.hero, r.rust);
      if (!hit) {
        if (r.rust) {
          // onRust 把牆打開的話，從撞牆前再走一次
          if (openRust) nodes.push({ h: copy(h), parent: node.parent, a: node.a, depth: node.depth });
          continue;
        }
        const k = key(r.hero);
        if (seen.has(k)) continue;
        seen.add(k);
      }
      nodes.push({ h: r.hero, parent: i, a, depth: node.depth + 1 });
      queue?.push(cost(r.hero, node.depth + 1), nodes.length - 1);
      if (hit) {
        const path = [];
        for (let n = nodes.at(-1); n.a; n = nodes[n.parent]) path.push(n.a);
        return { path: path.reverse(), hero: r.hero, states: nodes.length };
      }
    }
    node.h = null;
  }
  return { path: null, states: nodes.length };
}
