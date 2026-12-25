"""Optional project-local x64 Windows compiler bootstrap. No system install."""
import hashlib
import json
from pathlib import Path
import subprocess
import zipfile

here = Path(__file__).resolve().parent
tools = here.parent/'.work/tools'
tools.mkdir(parents=True,exist_ok=True)
for name,(url,digest) in json.loads((here/'tools.json').read_text()).items():
    archive = tools/name
    print('Preparing',name,flush=True)
    if not archive.exists() or hashlib.sha256(archive.read_bytes()).hexdigest()!=digest:
        subprocess.run(['curl.exe','-fsSL','--retry','3',url,'-o',archive],check=True)
    if hashlib.sha256(archive.read_bytes()).hexdigest()!=digest:
        raise ValueError('Compiler checksum failure for '+name)
    if name.endswith(('.xz','.exe')):
        args = ['--strip-components','2'] if name.endswith('.xz') else []
        subprocess.run(['tar.exe','-xf',archive,*args],cwd=tools,check=True)
        continue
    with zipfile.ZipFile(archive) as kit:
        for entry in kit.namelist():
            path=entry.replace('\\','/')
            if '..' in path.split('/') or path.endswith('/'): continue
            if name=='wdk.zip':
                if not path.startswith(('c/bin/','c/Include/wdf/','c/Lib/wdf/','c/tools/')): continue
                dst=tools/'wdk'/path
            elif path.startswith('Contents/VC/Tools/'): dst=tools/'vs'/path[9:]
            elif path.startswith(('c/Include/','c/bin/')): dst=tools/'sdk'/path[2:]
            elif path.startswith(('c/ucrt/','c/um/')): dst=tools/'sdk/Lib/10.0.26100.0'/path[2:]
            else: continue
            if tools not in dst.resolve().parents: raise ValueError(path)
            dst.parent.mkdir(parents=True,exist_ok=True)
            dst.write_bytes(kit.read(entry))
if not (tools/'cmake/cmake/data/bin/cmake.exe').exists():
    subprocess.run(['python','-m','pip','install','--target',tools/'cmake','cmake==3.31.6'],check=True)
