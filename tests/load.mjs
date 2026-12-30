// 把遊戲的檔案照瀏覽器的順序載進來，跟網頁用的是同一份程式。
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

export function load(...names) {
  for (const n of names) {
    const url = new URL(`../js/${n}.js`, import.meta.url);
    vm.runInThisContext(readFileSync(url, 'utf8'), { filename: `js/${n}.js` });
  }
  return code => vm.runInThisContext(code);
}
