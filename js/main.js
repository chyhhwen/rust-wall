// 把規則、畫面、聲音和鍵盤接起來。
{
  const KEYS = {
    ArrowLeft: 'left', KeyA: 'left', ArrowRight: 'right', KeyD: 'right', ArrowUp: 'up', KeyW: 'up', ArrowDown: 'down', KeyS: 'down',
    Space: 'jump', KeyZ: 'jump', KeyX: 'attack', KeyJ: 'attack', KeyC: 'dash', ShiftLeft: 'dash', KeyV: 'cover', KeyK: 'cover', KeyB: 'voice', KeyM: 'map', Tab: 'map', Escape: 'pause',
  };
  const SAVE_KEY = 'rust-well-save-1', STEP = 1 / 60;
  const canvas = document.getElementById('screen');
  const view = createView(canvas, (w, h) => Object.assign(document.createElement('canvas'), { width: w, height: h }));
  const sound = createSound(), down = new Set();
  // 按得很快、不到一格畫面就放開的鍵，也要算到
  const tapped = new Set();
  let game = null, last = 0, owed = 0;

  view.calm = matchMedia('(prefers-reduced-motion: reduce)').matches;

  // 瀏覽器可能不給存（例如無痕視窗），存不了就照樣玩
  function readSave() {
    try { return JSON.parse(localStorage.getItem(SAVE_KEY)); } catch { return null; }
  }
  function writeSave() {
    try { localStorage.setItem(SAVE_KEY, JSON.stringify(saveData(game))); } catch { say(game, '瀏覽器不讓我存檔，關掉分頁進度會不見。', 5); }
  }

  function resize() {
    const scale = Math.max(1, Math.min(4, canvas.clientWidth * devicePixelRatio / VIEW_W));
    canvas.width = Math.round(VIEW_W * scale);
    canvas.height = Math.round(VIEW_H * scale);
  }

  addEventListener('keydown', e => {
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    if (KEYS[e.code]) e.preventDefault();
    if (e.repeat) return;
    sound.start();
    if (e.code === 'KeyN') sound.toggle();
    if (!game) {
      if (e.code === 'KeyR') game = newGame();
      else if (KEYS[e.code] === 'jump' || e.code === 'Enter') game = newGame(readSave());
      if (game) game.prev = { jump: true };
      return;
    }
    if (KEYS[e.code]) { down.add(e.code); tapped.add(e.code); }
  });
  addEventListener('keyup', e => down.delete(e.code));
  addEventListener('blur', () => {
    down.clear();
    if (game?.mode === 'play') { game.mode = 'pause'; game.modeT = 0; }
  });
  addEventListener('resize', resize);

  function frame(now) {
    const dt = Math.min(0.1, (now - last) / 1000);
    last = now;
    if (game) {
      owed += dt;
      while (owed >= STEP) {
        owed -= STEP;
        const held = {};
        for (const code of [...down, ...tapped]) held[KEYS[code]] = true;
        tapped.clear();
        update(game, held, STEP);
      }
      for (const s of new Set(game.sounds)) sound.play(s);
      game.sounds.length = 0;
      if (game.saveNow) { game.saveNow = false; writeSave(); }
      sound.music(game.room.y > 0);
      drawFrame(view, game, dt);
    } else drawTitle(view, !!readSave(), dt);
    requestAnimationFrame(frame);
  }

  resize();
  canvas.focus();
  requestAnimationFrame(now => { last = now; frame(now); });
}
