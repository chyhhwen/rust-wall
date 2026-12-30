// 聲音。全部當場合成，沒有音檔。
// [波形, 起始頻率, 結束頻率, 秒數, 音量]，波形 noise 是雜訊
const SOUNDS = {
  jump: [['triangle', 260, 430, 0.12, 0.16]],
  dash: [['noise', 2600, 500, 0.24, 0.2]],
  swing: [['noise', 3200, 1400, 0.09, 0.1]],
  hit: [['square', 210, 90, 0.09, 0.12], ['noise', 2400, 700, 0.07, 0.16]],
  clank: [['triangle', 1250, 1120, 0.2, 0.12], ['triangle', 1870, 1700, 0.13, 0.07]],
  break: [['noise', 900, 120, 0.35, 0.3], ['square', 120, 45, 0.25, 0.1]],
  hurt: [['sawtooth', 330, 110, 0.22, 0.14]],
  dead: [['sawtooth', 240, 40, 0.8, 0.16]],
  heal: [['sine', 620, 930, 0.14, 0.16]],
  spit: [['sine', 180, 420, 0.13, 0.11]],
  wind: [['sawtooth', 70, 165, 0.42, 0.1]],
  gate: [['noise', 300, 70, 0.4, 0.34], ['square', 75, 40, 0.3, 0.13]],
  // 兩下、停、一下
  knock: [['triangle', 420, 300, 0.12, 0.3], ['triangle', 420, 300, 0.12, 0.3, 0.2], ['triangle', 420, 300, 0.16, 0.3, 0.72]],
  echo: [['sine', 360, 280, 0.3, 0.1], ['sine', 360, 280, 0.3, 0.1, 0.22], ['sine', 360, 280, 0.5, 0.1, 0.78]],
  water: [['noise', 500, 1800, 0.8, 0.13]],
  stop: [['noise', 1500, 150, 0.6, 0.12], ['square', 98, 82, 0.3, 0.06]],
  hiss: [['noise', 4200, 2600, 0.5, 0.06]],
  bell: [['sine', 1046, 1046, 0.7, 0.14], ['sine', 2093, 2093, 0.35, 0.05]],
  save: [['sine', 392, 392, 0.3, 0.13], ['sine', 523, 523, 0.45, 0.13, 0.13], ['sine', 659, 659, 0.6, 0.12, 0.26]],
  item: [['triangle', 330, 330, 0.3, 0.14], ['triangle', 440, 440, 0.3, 0.14, 0.14], ['triangle', 554, 554, 0.3, 0.14, 0.28], ['triangle', 659, 659, 0.8, 0.15, 0.42]],
};
// 背景音樂：慢慢撥的五聲音階，配一層低音
const NOTES = [220, 261.6, 293.7, 329.6, 392, 440];

function createSound() {
  let ac = null, out = null, noise = null, next = 0, muted = false;

  function tone([wave, from, to, len, vol, wait = 0]) {
    const t = ac.currentTime + wait, amp = ac.createGain();
    amp.gain.setValueAtTime(0.0001, t);
    amp.gain.exponentialRampToValueAtTime(vol, t + 0.008);
    amp.gain.exponentialRampToValueAtTime(0.0001, t + len);
    amp.connect(out);
    let src, pitch;
    if (wave === 'noise') {
      const filter = ac.createBiquadFilter();
      src = ac.createBufferSource();
      src.buffer = noise;
      src.loop = true;
      filter.type = 'lowpass';
      src.connect(filter).connect(amp);
      pitch = filter.frequency;
    } else {
      src = ac.createOscillator();
      src.type = wave;
      src.connect(amp);
      pitch = src.frequency;
    }
    pitch.setValueAtTime(from, t);
    pitch.exponentialRampToValueAtTime(to, t + len);
    src.start(t);
    src.stop(t + len + 0.02);
  }

  return {
    // 瀏覽器規定玩家按過鍵才能出聲
    start() {
      if (ac) { if (ac.state === 'suspended') ac.resume(); return; }
      const Audio = window.AudioContext || window.webkitAudioContext;
      if (!Audio) return;
      ac = new Audio();
      out = ac.createGain();
      out.gain.value = muted ? 0 : 0.7;
      out.connect(ac.destination);
      noise = ac.createBuffer(1, ac.sampleRate, ac.sampleRate);
      const data = noise.getChannelData(0);
      for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    },
    play(name) { if (ac) SOUNDS[name].forEach(tone); },
    music(deep) {
      if (!ac || ac.currentTime < next) return;
      next = ac.currentTime + 1.1 + Math.random() * 1.6;
      const n = NOTES[Math.floor(Math.random() * NOTES.length)] / (deep ? 2 : 1);
      tone(['sine', n, n, 2.6, 0.045]);
      if (Math.random() < 0.35) tone(['triangle', 55, 55, 4.5, 0.07]);
    },
    toggle() {
      muted = !muted;
      if (out) out.gain.value = muted ? 0 : 0.7;
    },
  };
}
