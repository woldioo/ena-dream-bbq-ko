// Run with Node 22+ from any directory. The report never edits translations.
import {readFileSync, mkdirSync, writeFileSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
import assert from 'node:assert/strict';

const file = path => new URL(path, import.meta.url);
const json = path => JSON.parse(readFileSync(file(path), 'utf8').replace(/^\uFEFF/, ''));
const profile = json('./dialogue-profile.json');
const calls = new Map(Object.entries(profile.calls).flatMap(([name, ids]) => ids.map(id => [id, name])));
const choices = new Set(profile.choices);
const widths = new Map(Object.entries(profile.advances).flatMap(([width, chars]) =>
    Array.from(chars, ch => [ch, Number(width)])));
const hangul = /[가-힣ㄱ-ㅣ]/u;
const tag = /<br\s*\/?>|\r?\n|<\/?(?:style|size|color|wave|wiggle|shake|sprite|b|i)\b[^>]*>|\{(?:fade [^}]+|\/|\d+)\}|./giu;

// Keep literal '<' (emoticons) and preserve nested size/style state across hard breaks.
function paragraphs(text, notes) {
    const parts = [[]], stack = [];
    let size = 48;
    for (const [token] of text.matchAll(tag)) {
        const t = token.toLowerCase();
        if (t.endsWith('\n') || t.startsWith('<br')) parts.push([]);
        else if (t.startsWith('<style=') || t.startsWith('<size=')) {
            stack.push(size);
            if (t === '<style=whisper>') size = 24;
            if (t.startsWith('<size=')) size = parseFloat(t.slice(6)) * (t.endsWith('%>') ? .48 : 1);
            if (!Number.isFinite(size)) throw Error('지원하지 않는 글자 크기 ' + token);
        } else if (t === '</style>' || t === '</size>') size = stack.pop() ?? 48;
        else if (t.startsWith('<sprite') || /^\{\d+\}$/.test(t)) notes.add('동적 내용');
        else if (Array.from(token).length === 1) {
            const w = widths.get(token) ?? (hangul.test(token) ? 48 : undefined);
            if (w === undefined) notes.add('미측정 문자');
            parts.at(-1).push({ch: token, w: (w ?? 48) * size / 48});
        }
    }
    return parts;
}

// Approximate TMP Normal wrapping with modern Hangul rules off. Prefer the last
// legal break before overflow. Punctuation and Latin runs can move as a group.
function wrap(chars, limit) {
    const lines = [];
    let start = 0;
    while (start < chars.length) {
        let pos = start, last = start, width = 0;
        for (; pos < chars.length; pos++) {
            const {ch, w} = chars[pos], next = chars[pos + 1]?.ch ?? '';
            if (width + w > limit && ch !== ' ') break;
            width += w;
            if (ch === ' ' || ch === '-' || (hangul.test(ch) &&
                !profile.noEnd.includes(ch) && !profile.noStart.includes(next))) last = pos + 1;
        }
        const end = pos === chars.length ? pos : last > start ? last : Math.max(start + 1, pos);
        // Test adjacency before trimming or skipping spaces at the wrap point.
        const split = start > 0 && hangul.test(chars[start-1].ch) && hangul.test(chars[start].ch);
        lines.push({s:chars.slice(start, end).map(x => x.ch).join('').trimEnd(), split});
        start = end;
        while (chars[start]?.ch === ' ') start++;
    }
    return lines.length ? lines : [{s:'', split:false}];
}
function review(entry) {
    const {id, ko} = entry;
    const call = calls.get(id), limit = call ? 730 : 1470;
    const notes = new Set(), parts = paragraphs(ko, notes);
    const type = choices.has(id) ? '선택지' : call ? '통화' : entry.category === '택시 기사' ? '택시' : '일반';
    if (choices.has(id)) notes.add('별도 UI');
    if (notes.size) return {entry, type, notes:[...notes], lines:[], score:0};
    const lines = [];
    let score = 0;
    const flag = (message, priority) => {notes.add(message); score = Math.max(priority, score)};
    for (const [p, chars] of parts.entries()) {
        const group = wrap(chars, limit);
        if (group.length > 1 && parts.length > 1) flag('강제·자동 혼재', 2);
        for (const [i, {s, split}] of group.entries()) {
            const kind = i ? '자동' : p ? '강제' : '시작';
            if (lines.length && s.trim()) {
                if (split) flag('어절 내부 개행', 3);
                if (/^[,.!?:;%)\]}’”]/u.test(s.trimStart())) flag('행두 문장부호', 3);
                if ((split || (!i && !/^이\s/u.test(s))) &&
                    /^(?:은|는|이|가|을|를|와|과|에|의|로|도|만|에서|에게|으로|까지|부터|처럼|한테)(?:\s|[,.!?]|$)/u.test(s)
                    && /[가-힣]$/u.test(lines.at(-1).s)) flag('조사 분리 후보', 2);
                if (s.replace(/[\s\p{P}]/gu, '').length <= 2) flag('짧은 줄', i ? 3 : 1);
            }
            lines.push({kind, s, split});
        }
    }
    if (call && lines.length > 3) flag('통화창 4줄 이상', 3);
    return {entry, type, call, limit, notes:[...notes], lines, score};
}

const sample = ko => review({id:'test', ko});
assert.equal(sample('가'.repeat(30)).lines.length, 1);
assert.equal(sample('가'.repeat(31)).lines[1].s, '가');
assert.equal(sample('<style=Whisper>'+'가'.repeat(60)+'</style>').lines.length, 1);
assert.equal(sample("가<''<br>나\n다").lines.length, 3);
assert.equal(sample('가'.repeat(30)+'가<br>다').score, 3);
assert.equal(review({id:calls.keys().next().value, ko:'가'.repeat(16)}).lines.length, 2);
assert.equal(sample('가'.repeat(30)+'  !').lines.length, 2);
assert.equal(sample('가'.repeat(30)+'!').lines.length, 1);
for (const [text, tail] of [
    ['아가씨? 여기가 뭐하는 덴 줄 알고 온 거야? 아니면 <style=Hint>눈알처럼 튕겨 나갈 거야?</style>', '갈 거야?'],
    ['일 말입니까! 네, 열심히 일하고 있습니다. 손님들을 <style=Hint>정화 행사</style>에 모셔다드리는 일이지요. 가시겠습니까?', '다드리는 일이지요. 가시겠습니까?']
]) {
    const result = sample(text);
    assert.equal(result.lines[1].s, tail);
    assert(result.lines[1].split && result.score === 3);
}
assert.equal(sample('가'.repeat(30)+' 다음 어절').score, 0);
assert.equal(sample('가'.repeat(30)+'  다음 어절').score, 0);
assert.equal(sample('한 문장<br>다음 문장').score, 0);
const entries = json('../translations/dialogue.json').entries;
const ids = new Set(entries.map(e => e.id));
for (const id of [...calls.keys(), ...choices]) assert(ids.has(id), '프로필 확인 필요 ' + id);
const rows = entries.map(review).sort((a,b) => b.score - a.score);
const total = filter => rows.filter(filter).length;
console.log('전체',rows.length,'검사',total(r=>r.lines.length),'우선',total(r=>r.score===3),
    '검토',total(r=>r.score===2),'참고',total(r=>r.score===1),'제외',total(r=>!r.lines.length));
for (const note of new Set(rows.flatMap(r=>r.notes))) console.log(note, total(r=>r.notes.includes(note)));
const esc = text => String(text).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;');
const labels = ['미검출','참고','검토','우선'];
const html = `<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>ENA 대사 줄바꿈 검수</title><style>
*{box-sizing:border-box}body{background:#121518;color:#edf0f3;font:15px/1.6 system-ui,sans-serif;max-width:1020px;margin:auto;padding:20px}
h1{font-size:25px;margin-bottom:4px}p,small,summary{color:#abb7c3}nav{position:sticky;top:0;background:#121518;padding:12px 0;display:flex;gap:8px;flex-wrap:wrap}
input,select{font:inherit;color:inherit;background:#20262d;border:1px solid #45505c;padding:7px;border-radius:5px}input{flex:auto;min-width:140px}
article{border:1px solid #313942;border-radius:10px;padding:16px 20px;background:#1a2026;margin:10px 0;overflow-wrap:anywhere}
b{color:#7bdfca}strong{color:#ffc181}section{padding:12px 0;font-size:16px}span{display:inline-block;font-size:12px;width:42px;color:#90a2b7}.auto{color:#ffc181}.hard{color:#7bdfca}
details{border-top:1px solid #303a43;padding-top:8px;white-space:pre-wrap}summary{cursor:pointer}output{align-self:center}code{color:#adbbca}
</style><h1>ENA: Dream BBQ · 대사 줄바꿈 검수</h1>
<p>게임 ${profile.version} · 기본 글꼴 48 · 일반 1,470 / 통화 730 UI 단위<br>
<b>강제</b>는 번역에 지정된 개행, <strong>자동</strong>은 예상 개행입니다. 작은 창에서 브라우저가 추가로 접은 줄에는 표식이 없습니다.
글꼴 변경, 강조 효과, 런타임 치환에 따라 달라질 수 있습니다. 선택지와 동적 내용 등은 별도 확인하세요.</p>
<nav><select id="level" aria-label="우선순위"><option value="flag">검수 후보</option><option value="3">우선</option><option value="split">어절 내부 개행</option><option value="auto">자동 개행 전체</option><option value="2">검토</option><option value="1">참고</option><option value="skip">별도 확인</option><option value="all">전체</option></select>
<select id="type" aria-label="대사 종류"><option value="">모든 대사</option>${['일반','택시','통화','선택지'].map(t=>'<option>'+t+'</option>').join('')}</select>
<input type="search" id="query" placeholder="대사, ID, 검수 사유 검색" aria-label="검색"><output></output></nav>
${rows.map(({entry:e,type,call,limit,notes,lines,score})=>`<article data-type="${type}" data-level="${lines.length?score:'skip'}">
<b>${lines.length ? labels[score] : '별도 확인'} · ${type}</b> <code>${esc(e.id)}</code> <small>${esc(call??'')}</small>
<br><strong>${notes.join(' · ')}</strong>
<section>${lines.length?lines.map(({kind,s,split},i)=>{
    let body=esc(s);
    if(split) body=body.replace(/^[가-힣ㄱ-ㅣ]+/u,'<strong>$&</strong>');
    if(lines[i+1]?.split) body=body.replace(/[가-힣ㄱ-ㅣ]+$/u,'<strong>$&</strong>');
    return '<div><span class="'+(kind==='자동'?'auto':kind==='강제'?'hard':'')+'">'+kind+'</span>'+body+'</div>';
}).join(''):esc(e.ko)}</section>
<details><summary>원문과 번역 비교</summary>${esc(e.en)}<br>${esc(e.ko)}</details></article>`).join('\n')}
<script>
const select = id => document.getElementById(id);
const cards = Array.from(document.querySelectorAll('article'), el=>({el,text:el.textContent.toLowerCase(),
    auto:!!el.querySelector('span.auto'),split:!!el.querySelector('section strong')}));
function filter(){
 let n=0;
 const level=select('level').value,type=select('type').value,q=select('query').value.trim().toLowerCase();
 for(const {el,text,auto,split} of cards){
 const v=el.dataset.level;
 el.hidden=!((level==='all'||level===v||(level==='auto'&&auto)||(level==='split'&&split)||(level==='flag'&&Number(v)>0))&&(!type||type===el.dataset.type)&&text.includes(q));
 if(!el.hidden)n++;
 }
 document.querySelector('output').textContent=n+' / '+cards.length;
}
document.querySelector('nav').addEventListener('input',()=>{filter();window.scrollTo(0,0)});filter()
</script></html>`;
mkdirSync(file('../dist/'), {recursive:true});
const report=file('../dist/dialogue-review.html');
writeFileSync(report, html);
console.log(fileURLToPath(report));
