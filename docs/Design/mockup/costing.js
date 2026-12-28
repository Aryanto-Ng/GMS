/* Mock-up Costing FG (docs/Design/Costing-UI.md). Data contoh; tidak ada server. Dimuat setelah skrip di index.html. */

const SIZES = ['S', 'M', 'L', 'XL'];
const rp = v => 'Rp ' + v.toLocaleString('id-ID', { maximumFractionDigits: 5 });
const num = s => { const v = parseFloat(String(s).replace(/\./g, '').replace(',', '.')); return isFinite(v) ? v : null; };
const tarif = (rate, adj, sec) => (rate > 0 && sec > 0 && adj >= 0) ? Math.round(rate * sec * (1 + adj / 100) * 1e5) / 1e5 : null;
const head = (crumb, title, acts = '', sub = '') => `<div class="crumb">${crumb}</div><div class="ph"><div><h1>${title}</h1>${sub ? `<div class="sub">${sub}</div>` : ''}</div><div class="acts">${acts}</div></div>`;
const stepper = (cur) => {
  const L = ['Draft', 'Pending Approval', 'Approved'];
  return `<div class="card"><div class="stp" role="list" aria-label="Siklus status">${L.map((t, i) => {
    const st = i < cur || cur === 2 ? 'done' : i === cur ? (i === 0 ? 'cur blue' : 'cur yel') : '';
    return `<div class="s ${st}"><div class="c">${st === 'done' ? ic('check') : i + 1}</div><b>${t}</b>${st === 'done' ? 'Selesai' : i === cur ? 'Berjalan' : 'Belum'}</div>`;
  }).join('')}</div></div>`;
};

/* ---------- dialog umum (480px / 720px) ---------- */
document.body.insertAdjacentHTML('beforeend', '<div class="modal-bg" id="m2"><div class="dlg" id="m2d" role="dialog" aria-modal="true" aria-labelledby="m2t"></div></div>');
function dialog(title, body, okText, onOk, opt = {}) {
  $('#m2d').className = 'dlg' + (opt.wide ? ' wide' : '');
  $('#m2d').innerHTML = `<h2 id="m2t">${title}</h2><div class="b">${body}${opt.reason ? '<div class="fld"><label for="m2r">Alasan<span class="req" aria-hidden="true">*</span></label><input class="in" id="m2r" aria-required="true"></div>' : ''}</div>
    <div class="f"><button class="btn" id="m2c">Batal</button><button class="btn ${opt.danger ? 'dng' : 'pri'}" id="m2ok" ${opt.reason ? 'disabled title="Isi alasan dahulu"' : ''}>${okText}</button></div>`;
  $('#m2').classList.add('open');
  $('#m2c').onclick = closeDialog;
  $('#m2ok').onclick = () => { closeDialog(); onOk(); };
  if (opt.reason) $('#m2r').oninput = e => { $('#m2ok').disabled = !e.target.value.trim(); };
  (opt.reason ? $('#m2r') : $('#m2c')).focus();
}
function closeDialog() { $('#m2').classList.remove('open'); }
document.addEventListener('keydown', e => { if (e.key === 'Escape') closeDialog(); });

/* ---------- Daftar Costing ---------- */
const COSTS = [
  ['CST-KMJ-001-v3', 'KMJ-001 Kemeja', 3, ['Draft', 'proc'], '1 Feb 2027', '–', 'cost-draft'],
  ['CST-CLN-004-v2', 'CLN-004 Celana', 2, ['Pending Approval', 'prog'], '15 Jan 2027', 'Siti', 'cost-appr'],
  ['CST-KMJ-001-v2', 'KMJ-001 Kemeja', 2, ['Active', 'ok'], '1 Des 2026', 'Siti', 'cost-kmj-v2'],
  ['CST-JKT-002-v2', 'JKT-002 Jaket', 2, ['Terjadwal', 'proc'], '1 Mar 2027', 'Rina', 'cost-jkt'],
  ['CST-RMP-003-v2', 'RMP-003 Rompi', 2, ['Rejected', 'warn'], '10 Jan 2027', 'Rina', 'cost-rmp'],
  ['CST-KMJ-001-v1', 'KMJ-001 Kemeja', 1, ['Superseded', 'obs'], '1 Nov 2026', '–', 'cost-kmj-v1'],
];
let costFilter = 'Semua';
function costList() {
  const rows = COSTS.filter(r => costFilter === 'Semua' || r[3][0] === costFilter);
  const chip = (t, n) => `<button class="chip" aria-pressed="${costFilter === t}" onclick="costFilter='${t}';draw()">${t} <i>${n}</i></button>`;
  return head('Master Data / Costing', 'Daftar Costing',
    `<button class="btn" onclick="toast('Berkas Excel diunduh (contoh)')">${ic('down')}Ekspor Excel</button><button class="btn pri" onclick="newCost()">${ic('plus')}Buat Costing</button>`) + `
  <div class="card pad0">
    <div class="dl-top"><div class="sw"><svg class="ic"><use href="#i-search"/></svg><input class="in srch" placeholder="Cari FG atau kode costing" aria-label="Cari costing"></div><select class="in" aria-label="Customer"><option>Customer: Semua</option></select><button class="btn" onclick="costFilter='Semua';draw()">Reset</button></div>
    <div class="chips" role="group" aria-label="Filter status">${['Semua', 'Draft', 'Pending Approval', 'Terjadwal', 'Active', 'Rejected', 'Superseded'].map(t => chip(t, t === 'Semua' ? COSTS.length : COSTS.filter(r => r[3][0] === t).length)).join('')}</div>
    <table><thead><tr><th>Kode</th><th>FG</th><th class="num">Versi</th><th>Status</th><th>Mulai berlaku</th><th>Diajukan oleh</th></tr></thead><tbody>
    ${rows.map(r => `<tr style="cursor:pointer" onclick="openTab('${r[6]}','${r[0]}')"><td class="mono"><a href="#" onclick="return false">${r[0]}</a></td><td>${r[1]}</td><td class="num">${r[2]}</td><td>${bd(r[3][0], r[3][1])}</td><td>${r[4]}</td><td>${r[5]}</td></tr>`).join('')}
    </tbody></table>
    <div class="dl-foot"><span>Menampilkan ${rows.length} dari ${COSTS.length}</span><div class="pager"><button class="on">1</button></div></div>
  </div>`;
}
function newCost() {
  dialog('Buat Costing', '<div class="fld"><label for="nfg">FG<span class="req" aria-hidden="true">*</span></label><select class="in" id="nfg"><option>CLN-010 · Celana Kerja</option></select><span class="sub">Disalin dari versi 1 (versi Approved terbaru).</span></div>', 'Buat Draft', () => toast('Draft CST-CLN-010-v2 dibuat (contoh)'));
}

/* ---------- Costing Draft: grid waktu standar ---------- */
const DRAFT = {
  dirty: false, date: '01/02/2027',
  lines: [
    { p: 'Jahit', rate: '5', adj: '0', sec: ['110', '120', '130', '140'] },
    { p: 'Pasang kerah', rate: '5', adj: '0', sec: ['90', '90', '95', ''] },
    { p: 'Pasang kancing', rate: '4', adj: '5', sec: ['40', '40', '45', '45'] },
  ],
};
const incomplete = () => DRAFT.lines.reduce((n, l) => n + l.sec.filter(s => tarif(num(l.rate), num(l.adj), num(s)) === null).length, 0);
function costDraft() {
  const inp = (i, key, j, v, label, cls = '') => `<input class="in ${cls}" value="${v}" inputmode="decimal" aria-label="${label}" data-i="${i}" data-k="${key}" data-j="${j}" oninput="draftInput(this)">`;
  return head('Master Data / Costing / CST-KMJ-001-v3', `<span class="mono">CST-KMJ-001-v3</span> ${bd('Draft', 'proc')}`,
    `<button class="btn dng" onclick="dialog('Buang draft ini?','<p>Draft tidak dapat dikembalikan.</p>','Buang Draft',()=>toast('Draft dibuang (contoh)'),{danger:1})">${ic('x')}Buang</button><button class="btn pri" id="ajukan" onclick="submitCost()">${ic('check')}Ajukan Approval</button>`,
    'KMJ-001 · Kemeja · disalin dari versi 2') + stepper(0) + `
  <div id="warn-incomplete"></div>
  <div class="card"><div class="cb"><div class="fgrid">
    <div class="fld"><label for="eff">Tanggal mulai berlaku<span class="req" aria-hidden="true">*</span></label><input id="eff" class="in" value="${DRAFT.date}" oninput="DRAFT.date=this.value;markDirty()"><span class="sub">Tidak boleh sebelum hari ini, harus setelah 1 Des 2026.</span></div>
    <div class="fld"><label for="note">Catatan</label><input id="note" class="in" placeholder="Alasan perubahan (opsional)" oninput="markDirty()"></div></div></div></div>
  <div class="card"><div class="ch">Waktu standar (detik) dan tarif per pcs</div><div class="cb qg" style="padding:0"><table role="grid">
    <thead><tr><th class="nm">Proses</th><th>Rate/detik (Rp)</th><th>Adj %</th>${SIZES.map(s => `<th>${s}</th>`).join('')}<th>Isi semua</th></tr></thead>
    <tbody>${DRAFT.lines.map((l, i) => `<tr><td class="nm">${l.p}</td><td>${inp(i, 'rate', 0, l.rate, l.p + ', rate per detik')}</td><td>${inp(i, 'adj', 0, l.adj, l.p + ', adjustment persen')}</td>
      ${l.sec.map((s, j) => `<td><div class="cell">${inp(i, 'sec', j, s, l.p + ', size ' + SIZES[j] + ', waktu standar detik')}<span class="sub" id="t${i}-${j}"></span></div></td>`).join('')}
      <td><button class="btn ico" aria-label="Isi semua size ${l.p}" title="Isi semua size" onclick="fillRow(${i})">${ic('refresh')}</button></td></tr>`).join('')}</tbody>
    <tfoot><tr><td class="nm">Total per pcs</td><td></td><td></td>${SIZES.map((s, j) => `<td class="num" id="tot${j}"></td>`).join('')}<td></td></tr></tfoot></table></div>
    <div class="cf"><span class="note" id="dnote"></span><button class="btn" onclick="toast('Perubahan dibatalkan (contoh)','info')">Batal</button><button class="btn" id="simpan" onclick="saveDraft()">Simpan Draft</button></div></div>`;
}
function recalc() {
  if (!$('#tot0')) return;
  const tot = SIZES.map(() => 0), miss = SIZES.map(() => 0);
  DRAFT.lines.forEach((l, i) => l.sec.forEach((s, j) => {
    const v = tarif(num(l.rate), num(l.adj), num(s)), el = $(`#t${i}-${j}`), box = el.previousElementSibling;
    el.textContent = v === null ? 'belum lengkap' : rp(v);
    el.className = v === null ? 'warn-t' : 'sub';
    box.classList.toggle('warnc', v === null);
    if (v === null) miss[j]++; else tot[j] += v;
  }));
  SIZES.forEach((s, j) => $('#tot' + j).textContent = miss[j] ? '—' : rp(tot[j]));
  const n = incomplete(), a = $('#ajukan');
  a.disabled = n > 0 || DRAFT.dirty;
  a.title = n ? `Lengkapi ${n} sel dahulu` : DRAFT.dirty ? 'Simpan draft dahulu' : '';
  $('#warn-incomplete').innerHTML = n ? `<div class="mb warn" role="status">${ic('alert')}<div class="t"><b>${n} sel belum lengkap.</b> Isi semua waktu standar sebelum mengajukan.</div></div>` : '';
  $('#dnote').innerHTML = DRAFT.dirty ? '<span class="dirty"></span>Belum disimpan' : 'Tidak ada perubahan';
}
function markDirty() { DRAFT.dirty = true; TABS['cost-draft'].dirty = true; drawTabs(); recalc(); }
function draftInput(el) {
  const l = DRAFT.lines[el.dataset.i];
  if (el.dataset.k === 'sec') l.sec[el.dataset.j] = el.value; else l[el.dataset.k] = el.value;
  markDirty();
}
function fillRow(i) {
  dialog('Isi semua size: ' + DRAFT.lines[i].p, '<div class="fld"><label for="fv">Waktu standar (detik)</label><input class="in" id="fv" inputmode="decimal" value="' + DRAFT.lines[i].sec[0] + '"></div>', 'Isi Semua', () => {
    const v = $('#fv').value; DRAFT.lines[i].sec = SIZES.map(() => v); markDirty(); draw();
  });
}
function saveDraft() { DRAFT.dirty = false; TABS['cost-draft'].dirty = false; drawTabs(); recalc(); toast('Draft disimpan'); }
function submitCost() {
  dialog('Ajukan CST-KMJ-001-v3?', `<dl class="kv"><dt>FG</dt><dd>KMJ-001 Kemeja</dd><dt>Mulai berlaku</dt><dd>${DRAFT.date}</dd><dt>Total per pcs</dt><dd>${SIZES.map((s, j) => s + ' ' + $('#tot' + j).textContent).join(' · ')}</dd></dl>`, 'Ajukan Approval', () => toast('Costing diajukan. Approver menerima notifikasi.'));
}

/* ---------- Approval ---------- */
const APPR = {
  role: 'manajer', view: 'diff', status: 'pending',
  lines: [
    { p: 'Jahit', rate: 5, old: [100, 110, 120, 130], neu: [110, 120, 130, 140] },
    { p: 'Obras', rate: 4, old: [60, 60, 70, 70], neu: [60, 60, 70, 70] },
    { p: 'Pasang resleting', rate: 5, old: [80, 80, 85, 90], neu: [75, 75, 80, 85] },
  ],
};
const delta = (a, b) => { const d = b - a; return d === 0 ? '' : `<span class="delta">${d > 0 ? '▲ +' : '▼ −'}${Math.abs(d).toLocaleString('id-ID')} (${d > 0 ? '+' : '−'}${Math.abs(d / a * 100).toLocaleString('id-ID', { maximumFractionDigits: 1 })}%)</span><span class="sr">${d > 0 ? 'naik' : 'turun'}</span>`; };
const totals = key => SIZES.map((s, j) => APPR.lines.reduce((t, l) => t + l.rate * l[key][j], 0));
function costAppr() {
  const o = totals('old'), n = totals('neu'), diff = APPR.view === 'diff';
  const changed = APPR.lines.reduce((c, l) => c + l.neu.filter((v, j) => v !== l.old[j]).length, 0);
  const avg = n.reduce((t, v, j) => t + (v - o[j]), 0) / SIZES.length;
  const st = { pending: ['Pending Approval', 'prog'], approved: ['Terjadwal', 'proc'], rejected: ['Rejected', 'warn'] }[APPR.status];
  const owner = APPR.role !== 'manajer', decide = APPR.role !== 'pengaju';
  let acts = '';
  if (APPR.status === 'pending') acts = (owner ? `<button class="btn" onclick="toast('Ajuan ditarik kembali ke Draft (contoh)')">${ic('refresh')}Tarik Kembali</button>` : '') + (decide ? `<button class="btn dng" onclick="rejectCost()">${ic('ban')}Tolak</button><button class="btn pri" onclick="approveCost()">${ic('check')}Setujui</button>` : '');
  if (APPR.status === 'approved') acts = `<button class="btn dng" onclick="dialog('Batalkan jadwal?','<p>Tarif versi 1 tetap berlaku.</p>','Batalkan Jadwal',()=>{APPR.status='pending';draw()},{danger:1,reason:1})">${ic('ban')}Batalkan Jadwal</button>`;
  if (APPR.status === 'rejected') acts = `<button class="btn pri" onclick="APPR.status='pending';draw()">${ic('edit')}Revisi</button>`;
  const roleChip = (k, t) => `<button class="chip" aria-pressed="${APPR.role === k}" onclick="APPR.role='${k}';draw()">${t}</button>`;
  const viewChip = (k, t) => `<button class="chip" aria-pressed="${APPR.view === k}" onclick="APPR.view='${k}';draw()">${t}</button>`;
  const cell = (l, j) => {
    const a = l.old[j], b = l.neu[j], ch = a !== b;
    return `<td class="${diff && ch ? 'chg' : ''}">${diff ? (ch ? `<div class="sub">${a} → <b>${b}</b> dtk</div><div>${rp(a * l.rate)} → <b>${rp(b * l.rate)}</b></div>${delta(a * l.rate, b * l.rate)}` : `<div class="sub">${b} dtk</div><div>${rp(b * l.rate)}</div>`) : `<div class="sub">${b} dtk</div><div>${rp(b * l.rate)}</div>`}</td>`;
  };
  return `<div class="mock-ctl" role="group" aria-label="Kontrol mock-up">Kontrol mock-up, lihat sebagai: ${roleChip('manajer', 'Manajer')}${roleChip('pengaju', 'Pengaju (Siti)')}${roleChip('admin', 'Administrator yang mengajukan')}</div>` +
    head('Master Data / Costing / CST-CLN-004-v2', `<span class="mono">CST-CLN-004-v2</span> ${bd(st[0], st[1])}`, acts, 'CLN-004 · Celana') +
    (APPR.status === 'rejected' ? '' : stepper(APPR.status === 'approved' ? 2 : 1)) +
    (APPR.status === 'pending' ? mbar('info', 'info', 'Diajukan oleh <b>Siti</b> pada 28 Des 2026 14:10. Berlaku mulai <b>15 Jan 2027</b>.') : '') +
    (APPR.status === 'pending' && APPR.role === 'pengaju' ? mbar('info', 'info', 'Ajuan Anda harus disetujui pengguna lain.') : '') +
    (APPR.status === 'approved' ? mbar('ok', 'check', 'Disetujui. Tarif berlaku untuk WO yang dirilis mulai <b>15 Jan 2027</b>.') : '') +
    (APPR.status === 'rejected' ? mbar('warn', 'alert', '<b>Ditolak:</b> waktu jahit size XL terlalu tinggi.') : '') + `
  <div class="tiles">
    <div class="st"><div class="l">Perubahan rata-rata per pcs</div><div class="v">${avg >= 0 ? '+' : '−'}${rp(Math.abs(avg))}</div></div>
    <div class="st"><div class="l">Sel berubah</div><div class="v">${changed} <small>dari ${APPR.lines.length * SIZES.length}</small></div></div>
    <div class="st"><div class="l">Dibandingkan dengan</div><div class="v">Versi 1</div><div class="d">berlaku sejak 1 Nov 2026</div></div>
  </div>
  <div class="card pad0"><div class="chips" role="group" aria-label="Tampilan grid">${viewChip('diff', 'Perbandingan')}${viewChip('new', 'Nilai baru')}</div><div class="qg"><table class="cmp">
    <thead><tr><th class="nm">Proses</th><th>Rate/detik</th>${SIZES.map(s => `<th>${s}</th>`).join('')}</tr></thead>
    <tbody>${APPR.lines.map(l => `<tr><td class="nm">${l.p}</td><td>${rp(l.rate)}</td>${SIZES.map((s, j) => cell(l, j)).join('')}</tr>`).join('')}</tbody>
    <tfoot><tr><td class="nm">Total per pcs</td><td></td>${SIZES.map((s, j) => `<td>${diff ? `<div class="sub">${rp(o[j])} →</div>` : ''}<div>${rp(n[j])}</div>${diff ? delta(o[j], n[j]) : ''}</td>`).join('')}</tr></tfoot></table></div></div>`;
}
function approveCost() {
  const o = totals('old'), n = totals('neu');
  dialog('Setujui CST-CLN-004-v2?', `<table><thead><tr><th>Size</th><th class="num">Total lama</th><th class="num">Total baru</th><th class="num">Selisih</th></tr></thead><tbody>${SIZES.map((s, j) => `<tr><td>${s}</td><td class="num">${rp(o[j])}</td><td class="num">${rp(n[j])}</td><td class="num">${n[j] >= o[j] ? '+' : '−'}${rp(Math.abs(n[j] - o[j]))}</td></tr>`).join('')}</tbody></table><p>Mulai berlaku <b>15 Jan 2027</b>. WO yang dirilis mulai tanggal ini memakai tarif baru.</p>`,
    'Setujui Costing', () => { APPR.status = 'approved'; draw(); toast('Costing disetujui'); }, { wide: 1 });
}
function rejectCost() { dialog('Tolak CST-CLN-004-v2?', '<p>Pengaju menerima notifikasi beserta alasannya.</p>', 'Tolak Costing', () => { APPR.status = 'rejected'; draw(); }, { danger: 1, reason: 1 }); }

/* ---------- Perubahan Biaya Massal ---------- */
const MASS = { pct: '10', date: '01/03/2027', preview: true, tab: 'hit', applied: false };
function costMass() {
  const p = num(MASS.pct) || 0, f = 1 + p / 100;
  const hit = [['KMJ-001 Kemeja', 'Jahit, Pasang kerah', 5, 1000, 1125], ['CLN-004 Celana', 'Jahit, Obras', 5, 1040, 1160], ['SRG-005 Seragam', 'Jahit', 4, 880, 960]];
  const skip = [['JKT-002 Jaket', 'Sudah punya jadwal pada atau setelah tanggal ini'], ['RMP-003 Rompi', 'Sudah punya versi terbuka (Rejected)'], ['TOP-009 Topi', 'Versi terbaru dari migrasi, belum ada waktu standar']];
  const chip = (k, t, n) => `<button class="chip" aria-pressed="${MASS.tab === k}" onclick="MASS.tab='${k}';draw()">${t} <i>${n}</i></button>`;
  const fld = (id, label, val, on, req = 1) => `<div class="fld"><label for="${id}">${label}${req ? '<span class="req" aria-hidden="true">*</span>' : ''}</label><input id="${id}" class="in" value="${val}" ${MASS.applied ? 'disabled' : ''} onchange="${on}"></div>`;
  const step = (i, t) => { const cur = MASS.applied ? 3 : MASS.preview ? 1 : 0, st = i < cur ? 'done' : i === cur ? 'cur blue' : ''; return `<div class="s ${st}"><div class="c">${st === 'done' ? ic('check') : i + 1}</div><b>${t}</b></div>`; };
  return head('Master Data / Costing / Perubahan Biaya Massal', `Perubahan Biaya Massal ${MASS.applied ? bd('Applied', 'ok') : bd('Draft', 'proc')}`,
    MASS.applied ? '' : `<button class="btn dng" onclick="toast('Perubahan massal dibatalkan (contoh)')">${ic('ban')}Batalkan</button><button class="btn pri" ${MASS.preview ? '' : 'disabled title="Buat ulang pratinjau dahulu"'} onclick="applyMass()">${ic('check')}Terapkan</button>`) + `
  <div class="card"><div class="stp">${step(0, 'Pilih')}${step(1, 'Pratinjau')}${step(2, 'Terapkan')}</div></div>
  ${MASS.preview ? '' : mbar('warn', 'alert', 'Kriteria berubah. <b>Buat ulang pratinjau</b> sebelum menerapkan.')}
  ${MASS.applied ? mbar('ok', 'check', '3 draft costing dibuat. Setiap draft tetap harus diajukan dan disetujui.') : ''}
  <div class="card"><div class="ch">Kriteria</div><div class="cb"><div class="fgrid">
    ${fld('mp', 'Persentase rate per detik (%)', MASS.pct, "MASS.pct=this.value;MASS.preview=false;draw()")}
    ${fld('md', 'Tanggal mulai berlaku', MASS.date, "MASS.date=this.value;MASS.preview=false;draw()")}
    ${fld('ma', 'Alasan', 'Penyesuaian UMK 2027', "")}
    <div class="fld"><label for="mc">Customer</label><select class="in" id="mc"><option>Semua</option></select></div>
    <div class="fld"><label for="mj">Jenis FG</label><select class="in" id="mj"><option>Semua</option></select></div>
    <div class="fld"><label for="mpr">Proses</label><select class="in" id="mpr"><option>Semua</option></select></div></div></div>
    ${MASS.applied ? '' : `<div class="cf"><span class="note"></span><button class="btn" onclick="toast('Draft disimpan')">Simpan Draft</button><button class="btn" onclick="MASS.preview=true;draw()">${ic('refresh')}Buat Pratinjau</button></div>`}</div>
  <div class="card pad0"><div class="chips">${chip('hit', 'Terdampak', hit.length)}${chip('skip', 'Dilewati', skip.length)}</div>
    ${MASS.tab === 'hit' ? `<table><thead><tr><th>FG</th><th>Proses</th><th>Rate/detik lama → baru</th><th>Total per pcs (S – XL)</th></tr></thead><tbody>${hit.map(r => `<tr><td>${r[0]}</td><td>${r[1]}</td><td>${rp(r[2])} → <b>${rp(Math.round(r[2] * f * 1e5) / 1e5)}</b></td><td>${rp(r[3])} – ${rp(r[4])} → <b>${rp(Math.round(r[3] * f * 1e5) / 1e5)} – ${rp(Math.round(r[4] * f * 1e5) / 1e5)}</b></td></tr>`).join('')}</tbody></table>`
      : `<table><thead><tr><th>FG</th><th>Alasan dilewati</th></tr></thead><tbody>${skip.map(r => `<tr><td>${r[0]}</td><td>${bd('Dilewati', 'warn', 'alert')} ${r[1]}</td></tr>`).join('')}</tbody></table>`}
    <div class="dl-foot"><span>Menampilkan 3 dari 3</span><span></span></div></div>`;
}
function applyMass() { dialog('Terapkan perubahan?', '<p><b>3 draft costing</b> akan dibuat. Setiap draft tetap harus diajukan dan disetujui.</p>', 'Terapkan', () => { MASS.applied = true; MASS.preview = true; draw(); }); }

/* ---------- Detail FG: tab Tarif hanya-baca ---------- */
function fgTarif() {
  return head('Master Data / Finished Goods / KMJ-001', `KMJ-001 · Kemeja ${bd('Siap Produksi', 'ok', 'check')}`, '<button class="btn">Salin dari FG lain</button>') +
    `<div class="itabs" role="tablist"><button>Umum</button><button>Size Berlaku (4)</button><button>Routing (3)</button><button class="on">Tarif</button><button>Kesiapan</button></div>` +
    mbar('info', 'info', 'Tarif baru berlaku mulai <b>1 Mar 2027</b> (<a href="#" onclick="return false">CST-KMJ-001-v4</a>).') + `
  <div class="card pad0"><div class="ch">Versi 2 · berlaku sejak 1 Des 2026<button class="btn" style="margin-left:auto" onclick="openTab('cost-list')">${ic('doc')}Buka Costing</button></div>
    <table><thead><tr><th>Proses</th>${SIZES.map(s => `<th class="num">${s}</th>`).join('')}</tr></thead><tbody>
    <tr><td>Jahit</td><td class="num">Rp 550</td><td class="num">Rp 600</td><td class="num">Rp 650</td><td class="num">Rp 700</td></tr>
    <tr><td>Pasang kerah</td><td class="num">Rp 450</td><td class="num">Rp 450</td><td class="num">Rp 475</td><td class="num">Rp 500</td></tr>
    <tr><td>Pasang kancing</td><td class="num">Rp 168</td><td class="num">Rp 168</td><td class="num">Rp 189</td><td class="num">Rp 189</td></tr>
    </tbody></table></div>`;
}

/* ---------- Dialog Rilis WO ---------- */
function woRelease() {
  return head('Produksi / Work Order / WO-202611-0009', `<span class="mono">WO-202611-0009</span> ${bd('Draft', 'proc')}`, `<button class="btn pri" onclick="releaseDialog()">${ic('check')}Rilis</button>`, 'KMJ-001 · PT Maju · tekan Rilis untuk melihat dialognya');
}
function releaseDialog() {
  dialog('Rilis WO-202611-0009?', `<div class="ok-line">${ic('check')}PO aktif</div><div class="ok-line">${ic('check')}FG Siap Produksi</div><div class="ok-line">${ic('check')}Qty tidak melebihi Sisa Rencana</div>
    <dl class="kv"><dt>Tarif</dt><dd><span class="mono">CST-KMJ-001-v2</span> (berlaku sejak 1 Des 2026)</dd></dl>
    <div class="mb warn">${ic('alert')}<div class="t">Tarif baru berlaku mulai <b>1 Mar 2027</b>. WO yang dirilis hari ini memakai tarif saat ini.</div></div><p>Routing dan tarif dibekukan dan tidak dapat diubah.</p>`,
    'Rilis WO', () => toast('WO dirilis (contoh)'));
}

/* ---------- daftar tab, menu, notifikasi ---------- */
Object.assign(TABS, {
  'cost-list': { title: 'Daftar Costing', render: costList },
  'cost-draft': { title: 'CST-KMJ-001-v3', render: costDraft },
  'cost-appr': { title: 'CST-CLN-004-v2', render: costAppr },
  'cost-mass': { title: 'Perubahan Biaya Massal', render: costMass },
  'fg-tarif': { title: 'KMJ-001', render: fgTarif },
  'wo-release': { title: 'WO-202611-0009', render: woRelease },
});
NAV.find(c => c.id === 'master').groups.push({ t: 'Costing', i: 'chart', items: [
  ['Daftar Costing', 'Waktu standar dan tarif per FG', 'list', 'cost-list'],
  ['Perubahan Biaya Massal', 'Naik atau turunkan rate banyak FG', 'layers', 'cost-mass'],
  ['Buat Costing', 'Versi tarif baru untuk sebuah FG', 'plus', 'cost-draft', 1],
  ['Contoh Approval', 'CST-CLN-004-v2 menunggu keputusan', 'check', 'cost-appr'],
  ['Contoh Tarif di FG', 'Tab Tarif hanya-baca', 'doc', 'fg-tarif'],
  ['Contoh Rilis WO', 'Versi tarif pada dialog Rilis', 'task', 'wo-release'],
] });
NOTIF.unshift({ t: 'CST-CLN-004-v2 menunggu approval', d: 'Diajukan Siti, berlaku mulai 15 Jan 2027.', w: 'Baru saja', tab: 'cost-appr', u: 1 });

/* kalkulasi ulang dan penanda menu setelah tiap render */
const drawBase = draw;
draw = function () {
  drawBase();
  if (active === 'cost-draft') recalc();
  if (active.startsWith('cost') || active === 'fg-tarif') $('#nav').querySelectorAll('button').forEach(b => b.classList.toggle('on', b.textContent.trim() === 'Master Data'));
};

{ const h = location.hash.slice(1); if (TABS[h]) { if (!open.includes(h)) open.push(h); active = h; } }
if (!open.includes('cost-list')) open.push('cost-list');
drawNotif(); draw();
