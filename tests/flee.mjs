// 最後一段的路：往上噴回宿舍，燈滅以後不能衝刺也不能噴，宿舍裡不管在哪裡都要走得到那扇門。
import assert from 'node:assert/strict';
import { load } from './load.mjs';
import { search } from './search.mjs';

const run = load('world', 'story', 'game');
const game = run('({ ROOMS, TILE, CELL_W, CELL_H, buildWorld, tileAt, roomAt, rustCluster, moveHero, newHero, touchesAcid, isSolid, flowAt })');
const { ROOMS, TILE, CELL_W, CELL_H } = game;
const world = game.buildWorld();
world.shut.clear();
world.shut.add('K'); // 門要到最後才開
const room = id => ROOMS.find(r => r.id === id), at = (id, x, y) => ({ x: (room(id).x * CELL_W + x) * TILE, y: (room(id).y * CELL_H + y) * TILE });
const inside = id => n => n.ground && game.roomAt(n.x + 5, n.y + 9)?.id === id;
const go = (hero, id, spot) => {
  const { path, hero: end } = search(game, hero, world, { toward: spot, goal: spot ? n => inside(id)(n) && Math.abs(n.x - spot.x) < 20 : inside(id) });
  assert.ok(path, `走不到 ${id}`);
  return [end, path.length / 10];
};

// 舊井筒頂端 → 夾層 → 水脈入口 → 水脈口 → 寢室
let hero = Object.assign(game.newHero(at('rise', 8, 6).x, at('rise', 8, 6).y), { hasDash: true, hasShade: true, hasBoost: true });
for (const [id, spot] of [['gap'], ['mouth'], ['descent', at('descent', 10, 13)], ['beds', at('beds', 86, 13)]]) {
  let time;
  [hero, time] = go(hero, id, id === 'beds' || id === 'descent' ? spot : undefined);
  console.log(`${room(id).name}　最快 ${time.toFixed(1)} 秒`);
}
// 燈滅了
for (const from of [hero, at('beds', 3, 13), at('boiler', 24, 13), at('kitchen', 3, 13), at('passage', 3, 13), at('stairs', 5, 13)]) {
  let h = Object.assign(game.newHero(from.x, from.y), { hasShade: true });
  const [end, time] = go(h, 'door', at('door', 4, 13));
  assert.ok(game.tileAt(world, Math.floor(end.x / TILE), Math.floor(end.y / TILE)) !== '#');
  console.log(`${game.roomAt(from.x, from.y).name}　沒有燈也走得到門口，最快 ${time.toFixed(1)} 秒`);
}
