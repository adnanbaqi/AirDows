# SPDX-License-Identifier: GPL-2.0-only
# Modified by the AirDows project on 2026-12-25 for the Windows release.
"""Verify the AirDows staging directory and Inno 6.7 installer without installing."""
from hashlib import sha256
from pathlib import Path
from distribution import NOTICE, crates, runtime_files, rust_notices
import lzma
import re
import struct
import sys

ROOT = Path(__file__).resolve().parents[1]
build = ROOT/'.work'
stage = build/'ReleaseStage'


def sources():
    for kind, stem, extensions in [('regproxy','winawdl_regproxy',('inf','cat','dll')),
                                   ('winusb','airdows_winusb',('inf','cat'))]:
        for ext in extensions:
            fname = stem+'.'+ext
            for location in ['runtime/driver/', 'tools/driver/']:
                yield location+fname, build/'drivers'/kind/fname
    yield 'runtime/airdows-engine.exe', build/'target/release/airdows-engine.exe'
    yield 'runtime/awdl/awdld.exe', build/'awdl/awdld.exe'
    for folder, suffix in [('iwxradio',''),('iwmradio','-iwm'),('mtkradio','-mtk'),
                           ('mtradio','-mt'),('qcaradio','-qca'),('rtw89radio','-rtw89'),
                           ('winawdl/radio','-rtl')]:
        name = 'airdows-radio'+suffix+'.exe'
        output = 'winawdl_radio.exe' if suffix in ('','-rtl') else name
        yield 'runtime/radio/'+name, build/'native'/folder/output
    for name in ['network.ps1','hardware.ps1','restore.cmd','restore.ps1','setup-tap.ps1']:
        yield 'runtime/'+name, ROOT/'Installer'/name


def verify_stage():
    files = dict(sources())
    inputs = runtime_files()
    if inputs.keys() & files.keys() or NOTICE in files:
        raise ValueError('Runtime input shadows a built file')
    files.update(inputs)
    expected = {name: path.read_bytes() for name, path in files.items()}
    expected[NOTICE] = rust_notices(crates())
    if '--prepare' in sys.argv:
        for name, data in expected.items():
            (stage/name).parent.mkdir(parents=True, exist_ok=True)
            (stage/name).write_bytes(data)
    actual = {p.relative_to(stage).as_posix() for p in stage.rglob('*') if p.is_file()}
    if actual != set(expected):
        raise ValueError('Staging mismatch: ' + str(actual ^ set(expected)))
    for name, data in expected.items():
        if data != (stage/name).read_bytes():
            raise ValueError('Staging mismatch for ' + name)
    print(f'PASS {len(actual)} components including licenses, engine, AWDL and seven radios')


def read_archive(path):
    data = path.read_bytes()
    def decode(buf, spec):
        return lzma.LZMADecompressor(format=lzma.FORMAT_RAW, filters=[spec]).decompress(buf, max_length=100_000_000)
    blob = decode(data[data.index(b'zlb\x1a')+5:], dict(id=lzma.FILTER_LZMA2, dict_size=8388608))
    pos = data.rindex(b'Inno Setup Setup Data') + 64 + 53
    tables = []
    for _ in range(2):
        size = struct.unpack_from('<Q', data, pos + 4)[0]
        pos += 13
        buf = data[pos:pos + size]
        pos += size
        compressed = b''.join(buf[i+4:i+4100] for i in range(0,len(buf),4100))
        props = lzma._decode_filter_properties(lzma.FILTER_LZMA1, compressed[:5])
        tables.append(decode(compressed[5:], props))
    names, records = tables
    names = re.findall(rb'\{\x00(?:a\x00p\x00p\x00|t\x00m\x00p\x00)\}\x00\\\x00(?:[\x20-\x7e]\x00)+',names)
    index = names.index('{app}\\README.md'.encode('utf-16le')) - 1
    paths = names[index:index+len(records)//89]
    if len(records) != len(paths) * 89:
        raise ValueError("Unexpected file table")
    for i, name in enumerate(paths):
        record = records[i*89:(i+1)*89]
        start, length = struct.unpack_from('<QQ', record,16)
        yield Path(name.decode('utf-16le')), blob[start:start+length], record[40:72]


def restore_image(data):
    # Inno Setup v3 CALL/JMP filter, applied separately to each 64 KiB buffer.
    image = bytearray(data)
    for off in range(0, len(data), 65536):
        for match in re.finditer(rb'[\xe8\xe9]....',data[off:off+65536],re.S):
            i = off + match.start() + 1
            if image[i+3] not in (0,255):
                continue
            value = (int.from_bytes(image[i:i+3],'little') - i - 4) & 0xffffff
            image[i:i+3] = value.to_bytes(3,'little')
            if value & 0x800000:
                image[i+3] ^= 255
    return image


verify_stage()
if '--stage' in sys.argv:
    sys.exit(0)
expected = {}
for base, prefix in (
    (build/'ReleaseStage/runtime',r'{app}\runtime'),
    (build/'ReleaseStage/tools',r'{tmp}\components')
):
    for file in base.rglob('*'):
        if file.is_file():
            expected[Path(prefix)/file.relative_to(base)] = file
for name in ('AirDows.exe','README.md','LICENSE','THIRD-PARTY-NOTICES.md'):
    expected[Path('{app}')/name] = build/'AirDows'/name

count = len(expected)
for name, data, digest in read_archive(build/'AirDows-Setup-x64.exe'):
    file = expected.pop(name)
    if sha256(data).digest() != digest:
        data = restore_image(data)
    if sha256(data).digest() != digest or data != file.read_bytes():
        raise ValueError('Payload mismatch for ' + str(name))
if expected:
    raise ValueError('Missing components: ' + str(expected))
print(f'PASS {count} installer files verified byte for byte')
