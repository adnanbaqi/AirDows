# SPDX-License-Identifier: GPL-2.0-only
"""Collect checked runtime inputs, dependency notices and matching release sources."""
from hashlib import sha256
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZIP_STORED, ZipFile
import json
import os
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
WORK = ROOT / '.work'
SNAPSHOT = WORK / 'source-inputs.json'
NOTICE = 'runtime/licenses/Rust-dependencies.txt'


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def runtime_files(import_missing=False):
    """The private legacy ZIP is only a migration input. Never extract it wholesale."""
    inputs = {}
    installer = ROOT / 'Installer'
    for line in (ROOT / 'Build/runtime.sha256').read_text('ascii').splitlines():
        expected, name = line.split('  ')
        path = installer / name
        if (not re.fullmatch(r'runtime/(licenses/[\w.-]+\.txt|awdl/wintun\.dll|radio/firmware/[\w.-]+\.bin)', name)
                or name in inputs or name == NOTICE):
            raise ValueError('Unexpected runtime input ' + name)
        if import_missing and not path.exists():
            legacy = installer / 'Dependencies.zip'
            if not legacy.exists():
                raise FileNotFoundError(f'Missing {path}. Use the complete AirDows source release.')
            with ZipFile(legacy) as bundle:
                data = bundle.read(name)
            if sha256(data).hexdigest() != expected:
                raise ValueError('Unverified input ' + name)
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        if digest(path) != expected:
            raise ValueError('Runtime checksum mismatch for ' + name)
        inputs[name] = path
    if len(inputs) != 20:
        raise ValueError('Review changes to the runtime file list before distribution')
    return inputs


def crates():
    """Use the same Windows toolchain and locked registry archives as native.ps1."""
    env = dict(os.environ, CARGO_TARGET_DIR=str(WORK / 'target'))
    tools = WORK / 'tools/bin'
    local = (tools / 'cargo.exe').exists()
    if local:
        env.update(CARGO_HOME=str(WORK / 'cargo'), PATH=str(tools) + os.pathsep + env['PATH'])
    def run(tool, *args):
        exe = tools / (tool + '.exe') if local else tool
        return subprocess.check_output([exe, *args], env=env, cwd=ROOT).decode('utf-8')

    host = re.search(r'^host: (\S+)', run('rustc', '-vV'), re.M)[1]
    target = env.get('CARGO_BUILD_TARGET') or host
    metadata = json.loads(run('cargo', 'metadata', '--locked', '--offline', '--format-version', '1',
                              '--filter-platform', target, '--manifest-path', 'Core/Cargo.toml'))
    lock = (ROOT / 'Core/Cargo.lock').read_text('utf-8')
    checksums = {}
    for block in lock.split('[[package]]')[1:]:
        fields = dict(re.findall(r'^(\w+) = "([^"]+)"', block, re.M))
        if 'checksum' in fields:
            checksums[fields['name'], fields['version']] = fields['checksum']
    for pkg in sorted(metadata['packages'], key=lambda p: (p['name'], p['version'])):
        directory = Path(pkg['manifest_path']).parent
        if not pkg['source'] and directory.is_relative_to(ROOT / 'Core'):
            continue
        archive = directory.parents[2] / 'cache' / directory.parent.name / (directory.name + '.crate')
        if digest(archive) != checksums[pkg['name'], pkg['version']]:
            raise ValueError('Cargo source mismatch for ' + directory.name)
        yield archive, pkg['license']


def rust_notices(packages):
    # Two published archives declare the MIT option without including a license file.
    credits = {'yasna-0.5.2': 'Copyright 2016 Masaki Hara',
               'rustls-cng-0.8.0': 'Author: Dmitry Pankratov'}
    mit = (ROOT / 'Installer/Libraries/QRCoder-MIT.txt').read_text('utf-8-sig')
    terms = mit[mit.index('Permission is hereby granted'):]
    intro = ['Windows Rust dependency inventory, including build and test dependencies.',
             'Original sources and file notices are in third-party/cargo in the source archive.', '']
    notices = {}
    for archive, license_id in packages:
        intro.append(f'{archive.stem}   {license_id or "See license file"}')
        texts = {}
        with tarfile.open(archive, 'r:gz') as crate:
            for entry in crate:
                if entry.isfile() and re.fullmatch(r'(?i)(licen[cs]e|notice|copying|copyright)([._-].*)?',
                                                    Path(entry.name).name):
                    texts[entry.name] = crate.extractfile(entry).read().decode('utf-8-sig')
        if not texts and archive.stem in credits and 'MIT' in license_id:
            texts[archive.stem] = credits[archive.stem] + '\n\n' + terms
        if not texts:
            raise ValueError('Review missing license for ' + archive.name)
        for name, text in sorted(texts.items()):
            notices.setdefault(text, []).append(name)
    for text, labels in notices.items():
        intro.extend(['', '=' * 72, *labels, '', text])
    return '\n'.join(intro).encode('utf-8')


def project_files():
    names = ['.gitignore', '.gitattributes', 'README.md', 'RELEASE.md', 'LICENSE',
             'THIRD-PARTY-NOTICES.md', 'Build Installer.cmd', 'Run Checks.cmd', 'Test AirDows.cmd']
    files = {name: ROOT / name for name in names}
    for folder in ('App', 'Build', 'Core', 'Installer', 'Radio', 'Tests'):
        for path in (ROOT / folder).rglob('*'):
            relative = path.relative_to(ROOT)
            if not path.is_file() or set(relative.parts) & {'target', '__pycache__', '.git'}:
                continue
            if relative.as_posix() == 'Installer/Dependencies.zip' or path.suffix == '.pyc':
                continue
            if relative.parts[:2] == ('Installer', 'runtime'):
                continue  # Added only from the verified list below.
            if not path.resolve().is_relative_to(ROOT) or path.suffix.lower() in {
                    '.exe', '.pfx', '.p12', '.pem', '.key', '.zip', '.log', '.env'}:
                raise ValueError('Review unexpected source file ' + str(relative))
            files[relative.as_posix()] = path
    files.update({'Installer/' + name: path for name, path in runtime_files().items()})
    return files


def qr_source():
    filename = 'QRCoder-1.6.0.zip'
    path = ROOT / 'third-party' / filename
    if not path.exists():
        path = WORK / filename
    if not path.exists():
        url = 'https://codeload.github.com/codebude/QRCoder/zip/refs/tags/v1.6.0'
        with urllib.request.urlopen(url, timeout=90) as response:
            content = response.read()
    else:
        content = path.read_bytes()
    if sha256(content).hexdigest() != 'e4c116ff13615e9d689936276f9b33277ab829037a8604288c47c4e2cf5e425e':
        raise ValueError('QRCoder source checksum mismatch')
    if not path.exists():
        path.write_bytes(content)
    return path


def snapshot(files):
    return {name: digest(path) for name, path in files.items()}


def package():
    files = project_files()
    hashes = json.loads(SNAPSHOT.read_text('utf-8'))
    if snapshot(files) != hashes:
        raise ValueError('Source files changed during compilation. Start a fresh build.')
    packages = list(crates())
    notice = WORK / 'ReleaseStage' / NOTICE
    if rust_notices(packages) != notice.read_bytes():
        raise ValueError('Cargo dependencies changed during packaging')
    extras = {'third-party/cargo/' + path.name: path for path, _ in packages}
    qr = qr_source()
    extras['third-party/' + qr.name] = qr
    extras['third-party/Rust-dependencies.txt'] = notice
    hashes.update(snapshot(extras))
    files.update(extras)
    setup = files['Installer/AirDows.iss'].read_text('utf-8-sig')
    version = re.search(r'^AppVersion=([\d.]+)$', setup, re.M)[1]
    prefix = f'AirDows-{version}/'
    release = ROOT / 'Release'
    with tempfile.TemporaryDirectory(dir=WORK) as temporary:
        folder = Path(temporary)
        source = folder / f'AirDows-{version}-source.zip'
        with ZipFile(source, 'w') as out:
            for name, path in sorted(files.items()):
                out.write(path, prefix + name, ZIP_STORED if path.suffix == '.crate' else ZIP_DEFLATED)
        with ZipFile(source) as archive:
            for name, expected in hashes.items():
                if sha256(archive.read(prefix + name)).hexdigest() != expected:
                    raise ValueError('Archived file mismatch for ' + name)
        assets = [source]
        for name in ('AirDows-Setup-x64.exe', 'AirDows-preview.png'):
            assets.append(Path(shutil.copyfile(WORK / name, folder / name)))
        sums = folder / 'SHA256SUMS.txt'
        sums.write_text(''.join(f'{digest(p)}  {p.name}\n' for p in assets), 'ascii', newline='\n')
        for item in [*assets, sums]:
            item.replace(release / item.name)


if __name__ == '__main__':
    if sys.argv[1:] == ['--snapshot']:
        runtime_files(import_missing=True)
        qr_source()
        SNAPSHOT.write_text(json.dumps(snapshot(project_files())), 'utf-8')
    elif len(sys.argv) == 1:
        package()
    else:
        sys.exit('Usage: distribution.py [--snapshot]')
