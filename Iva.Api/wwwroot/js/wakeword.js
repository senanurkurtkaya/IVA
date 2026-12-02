/*
 * IVA uyandırma kelimesi tanıyıcı (tamamen tarayıcıda çalışır).
 *
 * Yöntem: Kullanıcı "IVA" kelimesini birkaç kez söyler; her kaydın MFCC özellikleri (sesin "parmak izi")
 * şablon olarak saklanır. Dinlerken her konuşma bölümünün başı bu şablonlarla DTW (dinamik zaman bükme)
 * ile karşılaştırılır. Mesafe eşiğin altındaysa "IVA" denmiştir.
 *
 * - c0 (enerji) katsayısı atılır ve ortalama çıkarılır (CMN): ses yüksekliği ve mikrofon farkı azalır.
 * - Delta özellikleri (sesin nasıl değiştiği) eklenir: "İva" ile "İyi akşamlar" gibi başlangıçları ayırmaya yardım eder.
 *   Senin bilgisayarında Piper sesiyle yapılan karşılaştırmada en iyi ayrımı bu birleşim verdi.
 * - Açık uçlu DTW kullanılır: "IVA, nasılsın" gibi devam eden cümlelerde "IVA"nın nerede bittiği de bulunur.
 * - Eşleşmeyen ses hiçbir yere gönderilmez.
 */
(function (root) {
  'use strict';

  const SR = 16000;
  const FRAME = 400;      // 25 ms
  const HOP = 160;        // 10 ms
  const NFFT = 512;
  const NMEL = 26;
  const NCEP = 13;        // c0..c12; c0 atılır → 12 boyut
  const DIM = NCEP - 1;
  const VERSION = 2;
  const DELTA_WEIGHT = 2;      // delta özelliklerinin ağırlığı
  const FEAT_DIM = DIM * 2;

  // ---------- Önceden hesaplanan tablolar ----------
  const hamming = new Float32Array(FRAME);
  for (let i = 0; i < FRAME; i++) hamming[i] = 0.54 - 0.46 * Math.cos((2 * Math.PI * i) / (FRAME - 1));

  const hzToMel = (h) => 2595 * Math.log10(1 + h / 700);
  const melToHz = (m) => 700 * (Math.pow(10, m / 2595) - 1);

  const NBIN = NFFT / 2 + 1;
  const filterbank = (() => {
    const lo = hzToMel(60), hi = hzToMel(7600);
    const points = [];
    for (let i = 0; i < NMEL + 2; i++) points.push(Math.floor(((NFFT + 1) * melToHz(lo + ((hi - lo) * i) / (NMEL + 1))) / SR));
    const fb = [];
    for (let m = 1; m <= NMEL; m++) {
      const row = new Float32Array(NBIN);
      const [a, b, c] = [points[m - 1], points[m], points[m + 1]];
      for (let k = a; k < b; k++) row[k] = (k - a) / Math.max(1, b - a);
      for (let k = b; k <= c && k < NBIN; k++) row[k] = (c - k) / Math.max(1, c - b);
      fb.push(row);
    }
    return fb;
  })();

  const dct = (() => {
    const t = [];
    for (let k = 0; k < NCEP; k++) {
      const row = new Float32Array(NMEL);
      for (let m = 0; m < NMEL; m++) row[m] = Math.cos((Math.PI * k * (m + 0.5)) / NMEL);
      t.push(row);
    }
    return t;
  })();

  // Basit yinelemeli radix-2 FFT (yerinde)
  function fft(re, im) {
    const n = re.length;
    for (let i = 1, j = 0; i < n; i++) {
      let bit = n >> 1;
      for (; j & bit; bit >>= 1) j ^= bit;
      j ^= bit;
      if (i < j) { let t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
    }
    for (let len = 2; len <= n; len <<= 1) {
      const ang = (-2 * Math.PI) / len, wr = Math.cos(ang), wi = Math.sin(ang);
      for (let i = 0; i < n; i += len) {
        let cr = 1, ci = 0;
        for (let k = 0; k < len / 2; k++) {
          const a = i + k, b = a + len / 2;
          const tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
          re[b] = re[a] - tr; im[b] = im[a] - ti; re[a] += tr; im[a] += ti;
          const ncr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = ncr;
        }
      }
    }
  }

  // ---------- Özellik çıkarma ----------
  /** 16 kHz örneklerden MFCC çerçeveleri (her biri 12 boyutlu Float32Array). */
  function mfcc(samples) {
    const frames = [];
    if (samples.length < FRAME) return frames;
    const re = new Float64Array(NFFT), im = new Float64Array(NFFT), power = new Float64Array(NBIN), logMel = new Float64Array(NMEL);
    for (let start = 0; start + FRAME <= samples.length; start += HOP) {
      re.fill(0); im.fill(0);
      let prev = start > 0 ? samples[start - 1] : 0;
      for (let i = 0; i < FRAME; i++) {
        const s = samples[start + i];
        re[i] = (s - 0.97 * prev) * hamming[i];   // ön vurgulama + pencere
        prev = s;
      }
      fft(re, im);
      for (let k = 0; k < NBIN; k++) power[k] = re[k] * re[k] + im[k] * im[k];
      for (let m = 0; m < NMEL; m++) {
        let e = 0; const row = filterbank[m];
        for (let k = 0; k < NBIN; k++) if (row[k]) e += row[k] * power[k];
        logMel[m] = Math.log(Math.max(e, 1e-10));
      }
      const c = new Float32Array(DIM);
      for (let k = 1; k < NCEP; k++) {
        let v = 0; const row = dct[k];
        for (let m = 0; m < NMEL; m++) v += row[m] * logMel[m];
        c[k - 1] = v;
      }
      frames.push(c);
    }
    return frames;
  }

  /** 10 ms'lik enerji profili. */
  function frameRms(samples, hop = HOP) {
    const out = [];
    for (let s = 0; s + hop <= samples.length; s += hop) {
      let sum = 0;
      for (let i = 0; i < hop; i++) sum += samples[s + i] * samples[s + i];
      out.push(Math.sqrt(sum / hop));
    }
    return out;
  }

  /** Baştaki ve sondaki sessizliği atar. {start, end} örnek indeksleri döner. */
  function speechBounds(samples) {
    const rms = frameRms(samples);
    if (!rms.length) return { start: 0, end: 0 };
    const peak = Math.max(...rms);
    const sorted = [...rms].sort((a, b) => a - b);
    const floor = sorted[Math.floor(sorted.length * 0.1)] || 0;
    const thr = Math.max(floor * 2.5, peak * 0.08, 1e-4);
    let a = rms.findIndex((v) => v > thr);
    let b = rms.length - 1 - [...rms].reverse().findIndex((v) => v > thr);
    if (a < 0) return { start: 0, end: 0 };
    a = Math.max(0, a - 3); b = Math.min(rms.length - 1, b + 3);   // 30 ms pay
    return { start: a * HOP, end: (b + 1) * HOP };
  }

  /** Konuşma içeren süre (ms). */
  function voicedMs(samples) {
    const rms = frameRms(samples);
    if (!rms.length) return 0;
    const peak = Math.max(...rms);
    const thr = Math.max(peak * 0.1, 0.004);
    return rms.filter((v) => v > thr).length * (HOP / SR) * 1000;
  }

  // ---------- Normalizasyon ve delta ----------
  function meanOf(frames) {
    const mean = new Float64Array(DIM);
    for (const x of frames) for (let i = 0; i < DIM; i++) mean[i] += x[i] / frames.length;
    return mean;
  }

  /** Ortalamayı çıkarır (CMN) ve ±2 çerçevelik delta ekler → 24 boyut. */
  function features(frames, mean) {
    const m = mean || meanOf(frames);
    const base = frames.map((x) => Float32Array.from(x, (v, i) => v - m[i]));
    return base.map((x, t) => {
      const a = base[Math.max(0, t - 2)], b = base[Math.min(base.length - 1, t + 2)];
      const o = new Float32Array(FEAT_DIM);
      o.set(x);
      for (let i = 0; i < DIM; i++) o[DIM + i] = (b[i] - a[i]) * DELTA_WEIGHT;
      return o;
    });
  }

  // ---------- DTW ----------
  function dist(a, b) {
    let s = 0;
    for (let i = 0; i < FEAT_DIM; i++) { const d = a[i] - b[i]; s += d * d; }
    return Math.sqrt(s / FEAT_DIM);
  }

  /**
   * Açık uçlu DTW: şablonun tamamı, dizinin başından başlayan herhangi bir parçayla eşleşebilir.
   * Dönen: { score: yol uzunluğuna bölünmüş en iyi maliyet, end: dizide eşleşmenin bittiği çerçeve }.
   */
  function openEndDtw(tpl, seq) {
    const T = tpl.length, N = seq.length;
    if (!T || !N) return { score: Infinity, end: 0 };
    const INF = Number.POSITIVE_INFINITY;
    let prevCost = new Float64Array(N + 1).fill(INF), prevLen = new Float64Array(N + 1);
    let curCost = new Float64Array(N + 1), curLen = new Float64Array(N + 1);
    prevCost[0] = 0;
    for (let i = 1; i <= T; i++) {
      curCost.fill(INF); curLen.fill(0);
      // Eğim sınırı: konuşma hızı şablonun yarısı ile iki katı arasında olabilir
      const jMin = Math.max(1, Math.floor(i / 2.2)), jMax = Math.min(N, Math.ceil(i * 2.2) + 2);
      for (let j = jMin; j <= jMax; j++) {
        const d = dist(tpl[i - 1], seq[j - 1]);
        let best = prevCost[j - 1], len = prevLen[j - 1];                         // çapraz
        if (prevCost[j] < best) { best = prevCost[j]; len = prevLen[j]; }          // dikey
        if (curCost[j - 1] < best) { best = curCost[j - 1]; len = curLen[j - 1]; } // yatay
        if (best === INF) continue;
        curCost[j] = best + d; curLen[j] = len + 1;
      }
      [prevCost, curCost] = [curCost, prevCost];
      [prevLen, curLen] = [curLen, prevLen];
    }
    let score = INF, end = 0;
    for (let j = Math.max(1, Math.floor(T * 0.5)); j <= N; j++) {
      if (prevCost[j] === INF) continue;
      const s = prevCost[j] / prevLen[j];
      if (s < score) { score = s; end = j; }
    }
    return { score, end };
  }

  // ---------- Profil ----------
  /**
   * Kayıtlardan profil oluşturur. recordings: 16 kHz Float32Array dizisi.
   * Eşik, şablonların birbirine olan uzaklıklarından hesaplanır (birini dışarıda bırakarak).
   */
  function buildProfile(recordings) {
    const templates = [];
    for (const rec of recordings) {
      const { start, end } = speechBounds(rec);
      const raw = mfcc(rec.subarray(start, end));
      if (raw.length >= 12) templates.push(features(raw));
    }
    if (templates.length < 3) throw new Error('En az 3 geçerli kayıt gerekli.');

    const cross = [];
    for (let a = 0; a < templates.length; a++)
      for (let b = 0; b < templates.length; b++)
        if (a !== b) cross.push(openEndDtw(templates[a], templates[b]).score);

    const mean = cross.reduce((s, v) => s + v, 0) / cross.length;
    const sd = Math.sqrt(cross.reduce((s, v) => s + (v - mean) * (v - mean), 0) / cross.length);
    const max = Math.max(...cross);
    const threshold = Math.max(max * 1.15, mean + 2.5 * sd);

    return {
      version: VERSION,
      createdAt: new Date().toISOString(),
      threshold,
      stats: { mean, sd, max, count: templates.length },
      templates: templates.map((t) => t.map((f) => Array.from(f, (v) => Math.round(v * 1000) / 1000)))
    };
  }

  function loadProfile(json) {
    if (!json || json.version !== VERSION || !Array.isArray(json.templates) || !json.templates.length) return null;
    return { ...json, templates: json.templates.map((t) => t.map((f) => Float32Array.from(f))) };
  }

  /**
   * Bir konuşma bölümünün "IVA" ile başlayıp başlamadığına bakar.
   * sensitivity: 1 = varsayılan; büyüdükçe daha kolay tetiklenir.
   * Dönen restStart: "IVA"dan sonraki kısmın başladığı örnek indeksi.
   */
  function detect(profile, samples, sensitivity = 1) {
    const { start } = speechBounds(samples);
    const longest = Math.max(...profile.templates.map((t) => t.length));
    const window = samples.subarray(start, Math.min(samples.length, start + Math.ceil(longest * 2.3) * HOP + FRAME));
    const raw = mfcc(window);
    // Ortalama yalnızca olası "IVA" bölgesinden (ilk ~1,2 × en uzun şablon) alınır; devamındaki cümle etkilemesin.
    const head = raw.slice(0, Math.max(10, Math.round(longest * 1.2)));
    const feats = raw.length ? features(raw, meanOf(head)) : [];
    if (feats.length < 10) return { match: false, score: Infinity, threshold: profile.threshold, restStart: samples.length };

    const scores = profile.templates.map((t) => openEndDtw(t, feats)).sort((a, b) => a.score - b.score);
    // En iyi eşleşen şablon (ölçümde en iyi ayrımı bu verdi).
    const score = scores[0].score;
    const end = scores[0].end;
    const threshold = profile.threshold * sensitivity;
    return {
      match: score <= threshold,
      score,
      threshold,
      restStart: Math.min(samples.length, start + end * HOP + FRAME / 2)
    };
  }

  const api = { SR, mfcc, openEndDtw, speechBounds, voicedMs, buildProfile, loadProfile, detect };
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.IvaWake = api;
})(typeof window !== 'undefined' ? window : globalThis);
