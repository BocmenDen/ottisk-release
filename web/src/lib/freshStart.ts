declare const __BUILD__: string;
const KEY = 'ottisk.build';

try {
  if (localStorage.getItem(KEY) !== __BUILD__) {
    localStorage.clear();
    localStorage.setItem(KEY, __BUILD__);
  }
} catch {   }
