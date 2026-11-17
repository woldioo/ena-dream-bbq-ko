import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { crc32 } from 'node:zlib';

const [catalogDir, lockPath, stage, dllPlan] = process.argv.slice(2);
const digest = (data, algorithm = 'sha256') => createHash(algorithm).update(data).digest('hex');
const json = (path) => JSON.parse(readFileSync(path, 'utf8').replace(/^\uFEFF/, ''));
const align = (n, boundary = 4) => Math.ceil(n / boundary) * boundary;
const check = (condition, message) => { if (!condition) throw new Error(message); };
const trace = (location) => ['source_value', 'display_hook'].includes(location.role);
const matchText = (buffer, position, expected, label) => {
    const value = readString(buffer, position);
    check(value.text === expected, label + ' 기준 문구가 일치하지 않습니다.');
    return value;
};
function readString(buffer, position) {
    check(position >= 0 && position + 4 <= buffer.length, '문자열 위치가 잘못되었습니다.');
    const size = buffer.readUInt32LE(position);
    const end = position + 4 + size;
    check(align(end) <= buffer.length, '문자열 길이가 대상 범위를 벗어났습니다.');
    return { text: buffer.toString('utf8', position + 4, end), next: align(end) };
}
function stringBytes(value) {
    const data = Buffer.from(value, 'utf8');
    const field = Buffer.alloc(align(4 + data.length));
    field.writeUInt32LE(data.length);
    data.copy(field, 4);
    return field;
}
function replaceRanges(buffer, edits) {
    const parts = [];
    let cursor = 0;
    for (const { start, end, data } of edits.sort((a, b) => a.start - b.start)) {
        check(start >= cursor && end >= start && end <= buffer.length, '변경 범위가 겹치거나 파일을 벗어났습니다.');
        parts.push(buffer.subarray(cursor, start), data);
        cursor = end;
    }
    return Buffer.concat([...parts, buffer.subarray(cursor)]);
}
function unityFile(buffer) {
    check(buffer.readUInt32BE(8) === 22 && buffer[16] === 0 &&
        buffer.readBigUInt64BE(24) === BigInt(buffer.length), 'Unity 직렬화 파일 형식이 기준과 다릅니다.');
    const dataStart = Number(buffer.readBigUInt64BE(32));
    let cursor = buffer.indexOf(0, 48) + 5;
    const typeTree = buffer[cursor++] !== 0;
    const types = buffer.readUInt32LE(cursor);
    cursor += 4;
    for (let i = 0; i < types; i++) {
        const classId = buffer.readInt32LE(cursor);
        cursor += classId === 114 ? 39 : 23;
        if (typeTree) {
            cursor += 8 + 32 * buffer.readUInt32LE(cursor) + buffer.readUInt32LE(cursor + 4);
            cursor += 4 + 4 * buffer.readUInt32LE(cursor);
        }
    }
    const count = buffer.readUInt32LE(cursor);
    cursor += 4;
    const records = new Map();
    for (let i = 0; i < count; i++) {
        cursor = align(cursor);
        const id = buffer.readBigInt64LE(cursor).toString();
        const start = dataStart + Number(buffer.readBigUInt64LE(cursor + 8));
        const end = start + buffer.readUInt32LE(cursor + 16);
        check(cursor + 24 <= dataStart && end <= buffer.length && !records.has(id), 'Unity 객체 목록이 손상되었습니다.');
        records.set(id, { cursor, start, end });
        cursor += 24;
    }
    function object(id) {
        const record = records.get(id);
        check(record, 'Unity 객체를 찾지 못했습니다. PathID ' + id);
        return buffer.subarray(record.start, record.end);
    }
    function serialize(updates) {
        if (!updates.size) return buffer;
        const metadata = Buffer.from(buffer.subarray(0, dataStart));
        const parts = [metadata, buffer.subarray(dataStart)];
        let offset = buffer.length;
        for (const [id, data] of updates) {
            object(id);
            const record = records.get(id);
            const padding = align(offset - dataStart, 16) + dataStart - offset;
            offset += padding;
            metadata.writeBigUInt64LE(BigInt(offset - dataStart), record.cursor + 8);
            metadata.writeUInt32LE(data.length, record.cursor + 16);
            parts.push(Buffer.alloc(padding), data);
            offset += data.length;
        }
        metadata.writeBigUInt64BE(BigInt(offset), 24);
        return Buffer.concat(parts, offset);
    }
    return { object, serialize };
}

function catalogEntries() {
    const rows = new Map();
    for (const file of ['dialogue', 'settings', 'ui']) {
        for (const entry of json(join(catalogDir, file + '.json')).entries) {
            const { id, en, ko, locations } = entry;
            check(typeof id === 'string' && typeof en === 'string' && typeof ko === 'string' &&
                Array.isArray(locations) && locations.length, file + ' 항목 형식 오류 · ' + id);
            check(!rows.has(id), '번역 ID 중복 · ' + id);
            for (const location of locations) {
                check(location.stored_ko === undefined || typeof location.stored_ko === 'string',
                    'stored_ko 형식 오류 · ' + id);
            }
            const layout = digest(JSON.stringify([file, en, locations.map(({ stored_ko, ...location }) => location)]));
            rows.set(id, { id, en, ko, layout, locations });
        }
    }
    return rows;
}

const bundleFile = 'StreamingAssets/aa/StandaloneWindows64/yarndialogue_assets_all_7acf6b9d978e1fa4d72fa4cb2910adda.bundle';
const addressablesFile = 'StreamingAssets/aa/catalog.json';
const assemblyFile = 'Managed/JoelG.ENA4.dll';
const sceneFiles = ['level2', 'level11', 'resources.assets'];
const files = [...sceneFiles, assemblyFile, bundleFile, addressablesFile];

function bundleData(bundle) {
    const infoSize = bundle.readUInt32BE(38);
    const infoEnd = 64 + infoSize;
    const info = bundle.subarray(64, infoEnd);
    const cab = bundle.subarray(align(infoEnd, 16));
    check(bundle.toString('ascii', 0, 8) === 'UnityFS\0' && bundle.readUInt32BE(8) === 8 &&
        bundle.readBigUInt64BE(30) === BigInt(bundle.length) && bundle.readUInt32BE(42) === infoSize &&
        bundle.readUInt32BE(46) === 0x240 && info.readUInt32BE(16) === 1 &&
        info.readUInt32BE(20) === cab.length && info.readUInt32BE(24) === cab.length &&
        info.readUInt16BE(28) === 0 && info.readUInt32BE(30) === 1 &&
        info.readBigUInt64BE(34) === 0n && info.readBigUInt64BE(42) === BigInt(cab.length) &&
        info.toString('ascii', 54, 91) === 'CAB-74024cf513ad89d33b8720f05cb38d47\0',
        'Yarn UnityFS 번들 형식이 기준과 다릅니다.');
    function serialize(updated) {
        const head = Buffer.from(bundle.subarray(0, bundle.length - cab.length));
        head.writeBigUInt64BE(BigInt(head.length + updated.length), 30);
        head.writeUInt32BE(updated.length, 84);
        head.writeUInt32BE(updated.length, 88);
        head.writeBigUInt64BE(BigInt(updated.length), 106);
        return Buffer.concat([head, updated]);
    }
    return { cab, serialize };
}

function updateAddressables(buffer, oldBundle, oldCab, newBundle, newCab) {
    const document = JSON.parse(buffer.toString('utf8').replace(/^\uFEFF/, ''));
    const matchingIds = document.m_InternalIds.flatMap((name, index) =>
        name.endsWith(bundleFile.split('/').at(-1)) ? [index] : []);
    check(matchingIds.length === 1, 'Addressables에서 Yarn 번들 경로를 확정할 수 없습니다.');
    const entries = Buffer.from(document.m_EntryDataString, 'base64');
    const extra = Buffer.from(document.m_ExtraDataString, 'base64');
    const length = entries.readUInt32LE(0);
    check(entries.length === 4 + length * 28, 'Addressables 엔트리 구조가 기준과 다릅니다.');
    const offsets = [];
    for (let i = 0; i < length; i++) {
        const position = 4 + 28 * i;
        if (entries.readInt32LE(position) === matchingIds[0]) offsets.push(position + 16);
    }
    check(offsets.length === 1, 'Yarn 번들 옵션을 확정할 수 없습니다.');
    const start = entries.readInt32LE(offsets[0]);
    check(start >= 0 && extra[start] === 7, 'Yarn 번들 옵션 타입을 읽지 못했습니다.');
    let cursor = start + 1;
    for (let i = 0; i < 2; i++) cursor += 1 + extra[cursor];
    const contentLength = extra.readUInt32LE(cursor);
    const options = JSON.parse(extra.toString('utf16le', cursor + 4, cursor + 4 + contentLength));
    check(options.m_Crc === crc32(oldCab) && options.m_BundleSize === oldBundle.length,
        '기준 Yarn 번들의 CRC 또는 크기가 Addressables 목록과 다릅니다.');
    options.m_Crc = crc32(newCab);
    options.m_BundleSize = newBundle.length;
    options.m_Hash = digest(newCab, 'md5');
    const content = Buffer.from(JSON.stringify(options), 'utf16le');
    const size = Buffer.alloc(4);
    size.writeUInt32LE(content.length);
    entries.writeInt32LE(extra.length, offsets[0]);
    document.m_EntryDataString = entries.toString('base64');
    document.m_ExtraDataString = Buffer.concat([extra, extra.subarray(start, cursor), size, content]).toString('base64');
    return Buffer.from(JSON.stringify(document));
}

function yarnStrings(body, tasks) {
    let cursor = matchText(body, 28, 'en', 'Yarn 언어 테이블').next;
    cursor = matchText(body, cursor, 'en', 'Yarn 언어 코드').next;
    function readVector() {
        const count = body.readUInt32LE(cursor);
        cursor += 4;
        return Array.from({ length: count }, () => {
            const start = cursor;
            const value = readString(body, cursor);
            cursor = value.next;
            return { start, ...value };
        });
    }
    const keys = readVector();
    const values = readVector();
    check(keys.length === values.length && keys.length === tasks.length, 'Yarn 대사 목록의 항목 수가 일치하지 않습니다.');
    const edits = [];
    for (const { loc, old, next, id } of tasks) {
        const index = loc.index;
        check(keys[index]?.text === loc.key && values[index]?.text === old, id + ' 기준 대사가 일치하지 않습니다.');
        if (next !== old) edits.push({ start: values[index].start, end: values[index].next, data: stringBytes(next) });
    }
    return edits.length ? replaceRanges(body, edits) : body;
}

function varint(buffer, offset) {
    let value = 0n;
    for (let shift = 0n; shift <= 63n && offset < buffer.length; shift += 7n) {
        const byte = buffer[offset++];
        value |= BigInt(byte & 127) << shift;
        if (!(byte & 128)) return { value, offset };
    }
    throw new Error('Yarn ProtoBuf 숫자 형식에 오류가 있습니다.');
}
function encodeVarint(value) {
    const bytes = [];
    while (value >= 128) {
        bytes.push((value % 128) | 128);
        value = Math.floor(value / 128);
    }
    return Buffer.from([...bytes, value]);
}
function protobuf(buffer) {
    const fields = [];
    let offset = 0;
    while (offset < buffer.length) {
        const start = offset;
        const tag = varint(buffer, offset);
        const number = Number(tag.value >> 3n);
        const wire = Number(tag.value & 7n);
        offset = tag.offset;
        let value;
        switch (wire) {
            case 0: {
                const result = varint(buffer, offset);
                value = result.value;
                offset = result.offset;
                break;
            }
            case 1: offset += 8; break;
            case 2: {
                const length = varint(buffer, offset);
                offset = length.offset + Number(length.value);
                value = buffer.subarray(length.offset, offset);
                break;
            }
            case 5: offset += 4; break;
            default: throw new Error('지원하지 않는 Yarn ProtoBuf 필드 · ' + wire);
        }
        check(number && offset <= buffer.length, 'Yarn ProtoBuf 필드가 손상되었습니다.');
        fields.push({ number, wire, value, original: buffer.subarray(start, offset) });
    }
    return fields;
}
function encodeFields(fields) {
    return Buffer.concat(fields.flatMap((field) => field.updated === undefined ? [field.original] :
        [encodeVarint(field.number * 8 + 2), encodeVarint(field.updated.length), field.updated]));
}
const oneField = (fields, number, wire) => fields.find((field) => field.number === number && field.wire === wire);
function taxiStrings(body, tasks) {
    const start = matchText(body, 28, 'ENA4 Release', 'Yarn 프로그램').next;
    const end = start + 4 + body.readUInt32LE(start);
    const program = protobuf(body.subarray(start + 4, end));
    const titles = new Set(tasks.map(({ loc }) => loc.node));
    check(titles.size === 1, 'Yarn 택시 노드 이름이 일치하지 않습니다.');
    const nodes = program.filter((field) => field.number === 2 && field.wire === 2)
        .map((field) => ({ field, map: protobuf(field.value) }))
        .filter(({ map }) => titles.has(oneField(map, 1, 2)?.value.toString('utf8')));
    check(nodes.length === 1, '택시 대사 Yarn 노드를 확정할 수 없습니다.');
    const { field: nodeField, map } = nodes[0];
    const value = oneField(map, 2, 2);
    const node = protobuf(value.value);
    const instructions = node.filter((field) => field.number === 2 && field.wire === 2).map((field) => {
        const operands = protobuf(field.value);
        const inner = oneField(operands, 2, 2);
        const tokens = inner ? protobuf(inner.value) : [];
        return { field, operands, inner, tokens, opcode: oneField(operands, 1, 0)?.value,
            text: oneField(tokens, 1, 2) };
    });
    const slots = new Map();
    for (let i = 1; i < instructions.length; i++) {
        const store = instructions[i];
        const push = instructions[i - 1];
        if (store.opcode !== 14n || push.opcode !== 6n || !store.text || !push.text) continue;
        const key = store.text.value.toString('utf8');
        if (!slots.has(key)) slots.set(key, []);
        slots.get(key).push(push);
    }
    let changed = false;
    for (const { id, loc, old, next } of tasks) {
        const push = slots.get(loc.key)?.[loc.occurrence - 1];
        check(push?.text.value.toString('utf8') === old, id + ' 택시 대사의 기준 문구가 일치하지 않습니다.');
        if (old === next) continue;
        changed = true;
        push.text.updated = Buffer.from(next);
        push.inner.updated = encodeFields(push.tokens);
        push.field.updated = encodeFields(push.operands);
    }
    if (!changed) return body;
    value.updated = encodeFields(node);
    nodeField.updated = encodeFields(map);
    const updated = encodeFields(program);
    const aligned = Buffer.alloc(align(updated.length + 4));
    aligned.writeUInt32LE(updated.length);
    updated.copy(aligned, 4);
    return Buffer.concat([body.subarray(0, start), aligned, body.subarray(align(end))]);
}

function sceneOffsets(body) {
    const result = new Map();
    let cursor = readString(body, 28).next;
    function strings() {
        const count = body.readUInt32LE(cursor);
        cursor += 4;
        return Array.from({ length: count }, () => {
            const field = readString(body, cursor);
            cursor = field.next;
            return field.text;
        });
    }
    function record() {
        const scene = readString(body, cursor);
        cursor = scene.next + 4;
        strings();
        const key = scene.text + '.defaultInformation';
        result.set(key, cursor);
        cursor = readString(body, cursor).next + 12;
        const entries = body.readUInt32LE(cursor);
        cursor += 4;
        for (let i = 0; i < entries; i++) {
            const position = cursor;
            const entrance = readString(body, cursor);
            cursor = entrance.next + 12;
            for (const flag of strings()) result.set(scene.text + '.entranceInformation[' + flag + ']', position);
        }
    }
    record();
    const count = body.readUInt32LE(cursor);
    cursor += 4;
    for (let i = 0; i < count; i++) record();
    return result;
}
const popup = ['hasSupporterTitle', 'hasSupporterDescription', 'contentUnloadedTitle',
    'contentUnloadedDescription', 'nonSupporterTitle', 'nonSupporterDescription'];
function sceneOffset(body, { loc, id, old }) {
    switch (loc.field) {
        case 'm_text': return 88;
        case 'settingName': return 56;
        case 'settingDescription': return readString(body, 56).next;
        case 'format': return 32;
        case 'displayName': {
            const position = sceneOffsets(body).get(loc.key);
            check(position !== undefined, id + ' 저장 슬롯 장소를 찾지 못했습니다. ' + loc.key);
            return position;
        }
        default: {
            if (popup.includes(loc.field)) {
                let cursor = 44;
                for (let i = 0; i < popup.indexOf(loc.field); i++) cursor = readString(body, cursor).next;
                return cursor;
            }
            const encoded = stringBytes(old);
            const matches = [];
            let cursor = loc.asset ? readString(body, 28).next : 0;
            while ((cursor = body.indexOf(encoded, cursor)) !== -1) {
                if (cursor % 4 === 0) matches.push(cursor);
                cursor += 1;
            }
            // The pinned objects contain the same Korean text in two different fields.
            const sharedOffsets = {
                '6950': { title: 92, overridenAcquireText: 380 },
                '6953': { title: 96, overridenAcquireText: 344 },
                '7136': { title: 104, subtitle: 876 },
            };
            const known = sharedOffsets[loc.path_id]?.[loc.field];
            if (matches.length > 1 && matches.includes(known)) return known;
            check(matches.length === 1, id + ' Unity 문자열 위치를 확정할 수 없습니다. ' +
                loc.file + ':' + loc.path_id + '/' + loc.field + ' · 후보 ' + matches.join(', '));
            return matches[0];
        }
    }
}
function processScenes(tasks, results) {
    for (const file of sceneFiles) {
        const input = readFileSync(join(stage, file));
        const serialized = unityFile(input);
        const objects = new Map();
        const changes = new Map();
        for (const task of tasks.filter(({ loc }) => loc.file === file)) {
            const { loc, id, old, next } = task;
            const body = serialized.object(loc.path_id);
            const start = sceneOffset(body, task);
            const { next: end } = matchText(body, start, old, id + ' ' + loc.file + ':' + loc.path_id + '/' + loc.field);
            if (!objects.has(loc.path_id)) objects.set(loc.path_id, new Map());
            const fields = objects.get(loc.path_id);
            const prior = fields.get(start);
            check(!prior || (prior.old === old && prior.next === next),
                id + ' 동일한 Unity 필드에 서로 다른 번역이 지정되었습니다.');
            fields.set(start, { start, end, old, next });
        }
        for (const [pathId, fields] of objects) {
            const edits = [...fields.values()].filter(({ old, next }) => old !== next)
                .map(({ start, end, next }) => ({ start, end, data: stringBytes(next) }));
            if (edits.length) changes.set(pathId, replaceRanges(serialized.object(pathId), edits));
        }
        if (changes.size) results.set(file, serialized.serialize(changes));
    }
}
function processYarn(tasks, results) {
    const filename = join(stage, bundleFile);
    const input = readFileSync(filename);
    const bundle = bundleData(input);
    const unity = unityFile(bundle.cab);
    const changes = new Map();
    for (const [field, transform] of [['_stringTable.values', yarnStrings], ['compiledYarnProgram', taxiStrings]]) {
        const targets = tasks.filter(({ loc }) => loc.file === bundleFile && loc.field === field);
        const paths = new Set(targets.map(({ loc }) => loc.path_id));
        check(paths.size === 1, field + ' Yarn 객체를 확정할 수 없습니다.');
        const [pathId] = paths;
        const before = unity.object(pathId);
        const after = transform(before, targets);
        if (before !== after) changes.set(pathId, after);
    }
    const newCab = unity.serialize(changes);
    const newBundle = changes.size ? bundle.serialize(newCab) : input;
    const addressables = updateAddressables(readFileSync(join(stage, addressablesFile)), input, bundle.cab, newBundle, newCab);
    if (changes.size) {
        results.set(bundleFile, newBundle);
        results.set(addressablesFile, addressables);
    }
}
const placeholders = (value) => [...value.matchAll(/\{\d+(?:[^{}]*)\}|<sprite[^>]*>|<input[^>]*>/gi)]
    .map(([token]) => token).sort().join('\n');
function main() {
    const entries = catalogEntries();
    const baseline = json(lockPath);
    check(Object.keys(baseline.rows).length === entries.size, '번역 항목이 추가되거나 삭제되었습니다. 게임 위치 매핑을 확인하세요.');
    for (const file of files) {
        check(digest(readFileSync(join(stage, file))) === baseline.files[file], file + ' 기준 파일 SHA-256 불일치');
    }
    const tasks = [];
    let changedRows = 0;
    for (const [id, row] of entries) {
        const saved = baseline.rows[id];
        check(saved && saved[0] === row.layout, id + ' 원문 또는 게임 위치가 기준과 다릅니다.');
        const [, oldKo, stored] = saved;
        let changed = false;
        let applied = false;
        row.locations.forEach((loc, i) => {
            const old = stored[i] ?? oldKo;
            // Preserve a location-specific rendering until the editor explicitly changes it
            // or changes the common translation.
            const lookupInput = row.locations.some((other) => other.input === old && other.role === 'display_lookup');
            check(!lookupInput || loc.stored_ko === old, id + ' DLL 조회에 쓰이는 고정 문자열을 변경했습니다.');
            const next = !lookupInput && row.ko !== oldKo && loc.stored_ko === stored[i] ? row.ko : loc.stored_ko ?? row.ko;
            if (trace(loc)) return;
            check(files.includes(loc.file) &&
                (loc.file !== assemblyFile || ['literal', 'display_lookup'].includes(loc.role)) &&
                (loc.file !== bundleFile || ['_stringTable.values', 'compiledYarnProgram'].includes(loc.field)),
                id + ' 지원하지 않는 게임 위치 · ' + loc.file);
            applied = true;
            if (old !== next) {
                changed = true;
                check(placeholders(old) === placeholders(next), id + ' 치환 변수 또는 입력 아이콘 태그가 변경되었습니다.');
                check(!next.includes('\0'), id + ' 번역에 NUL 문자를 사용할 수 없습니다.');
            }
            tasks.push({ id, en: row.en, loc, old, next });
        });
        if (row.ko !== oldKo) check(applied, id + ' 게임에 적용할 위치가 없습니다.');
        if (changed) changedRows++;
    }
    const results = new Map();
    processScenes(tasks, results);
    processYarn(tasks, results);
    for (const [file, data] of results) writeFileSync(join(stage, file), data);
    writeFileSync(dllPlan, JSON.stringify(tasks.filter(({ loc }) => loc.file === assemblyFile)));
    console.log('번역 항목 ' + entries.size + '개 · 변경 ' + changedRows +
        '개 · 갱신한 Unity 파일 ' + results.size + '개');
}

try {
    main();
} catch (error) {
    console.error(error.message);
    process.exitCode = 1;
}
