// PDF export dialog (draft5m options, draft5u page picking): a thumbnail per page with select all / none, or only the objects selected in the
// drawing. Thumbnails are drawn by a second Renderer from the data the page already has; the PDF itself is written by the engine.
import { bridge } from './bridge';
import { Doc } from './doc';
import { Renderer, View } from './render';
import { esc, h } from './util';
import { L } from './i18n';

interface Page { label: string; x0: number; y0: number; x1: number; y1: number; paper: string; w: number; h: number }
let source: { doc: () => Doc | null; selection: () => string[] } = { doc: () => null, selection: () => [] };
export const setPdfSource = (s: typeof source) => { source = s; };
const recall = (k: string, d: boolean) => { try { const v = localStorage.getItem(k); return v === null ? d : v === '1'; } catch { return d; } };
const remember = (k: string, v: boolean) => { try { localStorage.setItem(k, v ? '1' : '0'); } catch { } };

/** Draws pages of a document (or only some of its objects) on small white canvases. */
class Thumbs {
  private gl = document.createElement('canvas'); private ov = document.createElement('canvas'); private rend = new Renderer(this.gl, this.ov);
  constructor(doc: Doc, only?: string[]) {
    const d = only ? Object.create(doc, { order: { value: only.filter(id => doc.ents.has(id)) } }) as Doc : doc;
    this.rend.dark = false; this.rend.setDoc(d);
  }
  async draw(c: HTMLCanvasElement, p: Page) {
    const dpr = Math.min(2, window.devicePixelRatio || 1), w = c.clientWidth || 190, hh = c.clientHeight || 134, m = Math.max(3, w * 10 / p.w);
    const pw = Math.max(1e-9, p.x1 - p.x0), ph = Math.max(1e-9, p.y1 - p.y0);
    const v: View = { cx: (p.x0 + p.x1) / 2, cy: (p.y0 + p.y1) / 2, scale: Math.min((w - 2 * m) / pw, (hh - 2 * m) / ph), w, h: hh, dpr };
    this.rend.draw(v, () => { }); await this.rend.imagesReady(); this.rend.draw(v, () => { });
    c.width = this.ov.width; c.height = this.ov.height; const ctx = c.getContext('2d')!;
    const bw = pw * v.scale * dpr + 2, bh = ph * v.scale * dpr + 2; ctx.beginPath(); ctx.rect((c.width - bw) / 2, (c.height - bh) / 2, bw, bh); ctx.clip();   // like the PDF: nothing of the neighbour sheets in the margin
    ctx.drawImage(this.gl, 0, 0); ctx.drawImage(this.ov, 0, 0);
  }
  dispose() { this.rend.gl?.getExtension('WEBGL_lose_context')?.loseContext(); }
}

/** Enter = export, Esc = cancel. `mode` = what to start with; without it: the selection when objects are selected, else the pages. */
export function showPdfExport(mode?: 'pages' | 'selection') {
  if (document.querySelector('.pdf-opt') || !(window as any).nxState?.file) return;
  const doc = source.doc(), ids = source.selection(); let how: 'pages' | 'selection' = ids.length && mode !== 'pages' ? 'selection' : 'pages';
  let pages: Page[] = []; const on = new Set<string>(); let last = -1, touched = false, closed = false; let thumbs: Thumbs | null = null, selThumbs: Thumbs | null = null;
  const chk = (f: string, v: boolean, t: string) => `<label class="opt"><input type="checkbox" data-f="${f}" ${v ? 'checked' : ''}> <span>${t}</span></label>`;
  const dlg = h(`<div class="modal-bg pdf-opt"><div class="modal"><h3>${L('Export PDF', 'PDF 내보내기')}</h3>
    <div class="tabs"><button class="pill h26" data-how="pages">${L('Pages', '쪽 고르기')}</button><button class="pill h26" data-how="selection" ${ids.length ? '' : 'disabled'} title="${L('Drag over objects in the drawing first', '먼저 도면에서 드래그로 객체를 선택하세요')}">${L('Selected objects only', '선택한 객체만')} (${ids.length})</button></div>
    <div class="p-pages"><div class="bar"><button class="pill h26" data-b="all">${L('Select all', '전체 선택')}</button><button class="pill h26" data-b="none">${L('Select none', '선택 해제')}</button><span class="n"></span><span class="tip">${L('Shift + click = range', 'Shift + 클릭 = 범위')}</span></div><div class="grid"><p>${L('Finding the pages …', '쪽을 찾는 중 …')}</p></div></div>
    <div class="p-sel"><canvas></canvas><p>${L('Only the selected objects are printed, fitted to one page.', '선택한 객체만 한 쪽에 맞춰 나옵니다. 선택하지 않은 객체는 나오지 않습니다.')}</p></div>
    <div class="opts">${chk('mono', recall('nx.pdf.mono', false), `<b>${L('Monochrome', '흑백')}</b> — ${L('every line and text in black, no colour', '모든 선과 문자를 검정으로, 색 없이')}`)}
    <div class="extra">${chk('sheets', true, L('Also one file per page', '쪽마다 파일 하나씩도 만들기'))}${chk('overview', true, L('Also an overview (whole drawing on one page)', '전체 도면을 한 장에 담은 개요 파일도 만들기'))}</div></div>
    <div class="btns"><button class="pill" data-b="cancel">${L('Cancel', '취소')}</button><button class="pill primary" data-b="go">${L('Export', '내보내기')}</button></div></div></div>`);
  const $ = <T extends HTMLElement>(s: string) => dlg.querySelector(s) as T; const box = (f: string) => $<HTMLInputElement>(`[data-f=${f}]`); const go = $<HTMLButtonElement>('[data-b=go]');
  const sync = () => {
    dlg.querySelectorAll('[data-how]').forEach(b => b.classList.toggle('primary', (b as HTMLElement).dataset.how === how));
    $('.p-pages').style.display = $('.extra').style.display = how === 'pages' ? '' : 'none'; $('.p-sel').style.display = how === 'selection' ? '' : 'none';
    dlg.querySelectorAll('.pg').forEach((el, i) => { const s = on.has(pages[i].label); el.classList.toggle('on', s); el.setAttribute('aria-pressed', String(s)); (el.querySelector('input') as HTMLInputElement).checked = s; });
    $('.n').textContent = pages.length ? L(`${on.size} of ${pages.length} pages`, `${pages.length}쪽 중 ${on.size}쪽 선택`) : '';
    if (!touched) box('sheets').checked = box('overview').checked = on.size === pages.length;   // picked pages: just those, unless asked otherwise
    go.disabled = how === 'pages' && on.size === 0;
  };
  const drawSel = () => {
    if (!doc || selThumbs || !ids.length) return; let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    for (const id of ids) { const b = doc.geomOf(id)?.bbox; if (b) { x0 = Math.min(x0, b[0]); y0 = Math.min(y0, b[1]); x1 = Math.max(x1, b[2]); y1 = Math.max(y1, b[3]); } }
    if (!isFinite(x0)) return; const land = x1 - x0 >= y1 - y0; selThumbs = new Thumbs(doc, ids); const c = $<HTMLCanvasElement>('.p-sel canvas'); c.style.aspectRatio = land ? '420 / 297' : '297 / 420';
    selThumbs.draw(c, { label: 'selection', x0, y0, x1, y1, paper: '', w: land ? 420 : 297, h: land ? 297 : 420 });
  };
  const loadPages = async () => {
    try { pages = await bridge.call('pdfPages') ?? []; } catch (e: any) { $('.grid').textContent = String(e?.message ?? e); return; }
    if (closed) return; pages.forEach(p => on.add(p.label));
    $('.grid').innerHTML = pages.map((p, i) => `<div class="pg" role="button" tabindex="0" data-i="${i}"><canvas style="aspect-ratio:${p.w} / ${p.h}"></canvas><span class="cap"><input type="checkbox" tabindex="-1"> <b>${i + 1}</b> ${p.label === 'rest' ? L('outside the sheets', '시트 밖 내용') : L('page', '쪽')}<i>${esc(p.paper)}</i></span></div>`).join('');
    sync(); if (!doc) return; const cs = Array.from(dlg.querySelectorAll('.pg canvas')) as HTMLCanvasElement[];
    await new Promise(r => setTimeout(r)); if (closed) return; thumbs = new Thumbs(doc);
    for (let i = 0; i < pages.length && !closed; i++) { await thumbs.draw(cs[i], pages[i]); cs[i].dataset.done = '1'; await new Promise(r => setTimeout(r)); }   // one at a time: the dialog stays usable
  };
  const close = () => { closed = true; document.removeEventListener('keydown', onKey, true); thumbs?.dispose(); selThumbs?.dispose(); dlg.remove(); };
  const start = () => {
    if (go.disabled) return; const mono = box('mono').checked; remember('nx.pdf.mono', mono);
    const args: any = { mono };
    if (how === 'selection') Object.assign(args, { ids, sheets: false, overview: false });
    else if (pages.length) { if (on.size < pages.length) args.pages = pages.filter(p => on.has(p.label)).map(p => p.label); if (args.pages || touched) Object.assign(args, { sheets: box('sheets').checked, overview: box('overview').checked }); }
    close(); bridge.call('exportPdfDialog', args);
  };
  const toggle = (i: number, range: boolean) => {
    const v = !on.has(pages[i].label); const [a, b] = range && last >= 0 ? [Math.min(last, i), Math.max(last, i)] : [i, i];
    for (let k = a; k <= b; k++) if (v) on.add(pages[k].label); else on.delete(pages[k].label);
    last = i; sync();
  };
  const onKey = (e: KeyboardEvent) => {
    e.stopPropagation(); const pg = (document.activeElement as HTMLElement | null)?.closest?.('.pg') as HTMLElement | null;
    if (e.key === 'Escape') { e.preventDefault(); close(); }
    else if (e.key === ' ' && pg) { e.preventDefault(); toggle(+pg.dataset.i!, false); }
    else if (e.key === 'Enter' && !(document.activeElement as HTMLElement | null)?.matches?.('.pdf-opt button:not([data-b=go])')) { e.preventDefault(); start(); }
  };
  document.addEventListener('keydown', onKey, true);
  dlg.addEventListener('change', e => { const f = (e.target as HTMLElement).dataset.f; if (f === 'sheets' || f === 'overview') touched = true; });
  dlg.addEventListener('click', e => {
    const t = e.target as HTMLElement; const pg = t.closest('.pg') as HTMLElement | null; const b = (t.closest('[data-b]') as HTMLElement | null)?.dataset.b; const w = (t.closest('[data-how]') as HTMLElement | null)?.dataset.how;
    if (pg) toggle(+pg.dataset.i!, e.shiftKey); else if (w) { how = w as any; sync(); if (how === 'selection') drawSel(); }
    else if (b === 'all') { pages.forEach(p => on.add(p.label)); sync(); } else if (b === 'none') { on.clear(); sync(); }
    else if (b === 'go') start(); else if (b === 'cancel' || t === dlg) close();
  });
  document.body.append(dlg); sync(); go.focus(); if (how === 'selection') drawSel(); loadPages();
}
