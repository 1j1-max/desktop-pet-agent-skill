"""Entry point inside Blender. Build a portable, self-checking WPF companion."""
from pathlib import Path
import argparse
import json
import os
import runpy
import shutil
import struct
import subprocess
import sys
import tempfile
import zipfile

HERE=Path(__file__).resolve().parent
ASSETS=HERE.parent/'assets'
NET=Path(os.environ.get('SystemRoot','C:/Windows'))/'Microsoft.NET/Framework64/v4.0.30319'

def run(command,seconds):
    p=subprocess.run([str(i) for i in command],timeout=seconds,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,
        creationflags=subprocess.CREATE_NO_WINDOW,stdin=subprocess.DEVNULL)
    if p.returncode:
        text=p.stdout.decode('utf-8','replace')[-2400:]
        raise RuntimeError('Local check failed with exit code %s\n%s'%(p.returncode,text))
    if p.stdout.strip(): print(p.stdout.decode('utf-8','replace')[-1200:])

def compile_pet(folder,data,icon=None):
    exe=folder/'Pet.exe'
    dlls=['System','System.Core','System.Xaml','System.Xml','System.Web.Extensions','System.Drawing','System.Windows.Forms',
          'WPF/PresentationCore','WPF/PresentationFramework','WPF/WindowsBase']
    refs=[NET/(d+'.dll') for d in dlls]
    source=[ASSETS/item for item in ['Agent.cs','Body.cs','Desktop.cs','Start.cs']]
    args=[NET/'csc.exe','/nologo','/noconfig','/utf8output','/target:winexe','/platform:x64',
          '/codepage:65001','/optimize+','/resource:'+str(data)+',body.pet','/out:'+str(exe)]
    if icon is not None:args.append('/win32icon:'+str(icon))
    run(args+['/r:'+str(d) for d in refs]+source,120)
    return exe

def check_binary(src):
    if src.suffix.lower()!='.fbx' or not src.is_file():
        raise ValueError('Select one local .fbx file.')
    with src.open('rb') as f: sig=f.read(27)
    if not sig.startswith(b'Kaydara FBX Binary  \x00\x1a\x00'):
        raise ValueError('This preview requires a binary FBX. Please use the binary export option.')
    if len(sig)<27 or int.from_bytes(sig[23:27],'little')<7100:
        raise ValueError('Please re-export in binary FBX 7.1 or newer.')

def target(src,folder):
    if folder is not None:
        path=folder.resolve()
        if path.exists():raise FileExistsError('Output already exists. Choose a new folder.')
        return path
    path=src.with_name(src.stem+'-pet')
    n=2
    while path.exists():
        path=src.with_name(src.stem+'-pet-'+str(n));n+=1
    return path

def build():
    if os.name!='nt' or not (NET/'csc.exe').is_file() or not (NET/'WPF/PresentationCore.dll').is_file():
        raise RuntimeError('Windows x64 with the .NET Framework 4 desktop compiler and WPF is required.')
    p=argparse.ArgumentParser(description='Create a local desktop companion from one binary FBX.')
    p.add_argument('source',type=Path)
    p.add_argument('--out',type=Path)
    p.add_argument('--front',choices=['front','left','right','back'],default='front')
    p.add_argument('--head',default='auto')
    p.add_argument('--texture-dir',type=Path)
    p.add_argument('--pose',type=int)
    p.add_argument('--open-folder',action='store_true')
    a=p.parse_args(sys.argv[sys.argv.index('--')+1:])
    a.source=a.source.resolve(strict=True)
    check_binary(a.source)
    if a.texture_dir:
        a.texture_dir=a.texture_dir.resolve(strict=True)
        if not a.texture_dir.is_dir(): raise ValueError('Texture folder not found.')
    out=target(a.source,a.out)
    out.parent.mkdir(exist_ok=True,parents=True)
    print('[1/3] Inspecting FBX and building local mesh data...',flush=True)
    with tempfile.TemporaryDirectory(prefix='.pet-build-',dir=out.parent) as tmp:
        temp=Path(tmp)
        stage=temp/'product';stage.mkdir()
        a.destination=temp
        module=runpy.run_path(str(HERE/'convert.py'))
        module['export'](a)
        report=json.loads((temp/'report.json').read_text(encoding='utf-8'))
        print('[2/3] Compiling Windows desktop app...',flush=True)
        # Create the executable icon from the same character, without shipping a private path.
        preview=compile_pet(temp,temp/'body.pet')
        tile=temp/'icon.png'
        run([preview,'--icon',tile],90)
        png=tile.read_bytes()
        icon=temp/'character.ico'
        icon.write_bytes(struct.pack('<HHHBBBBHHII',0,1,1,128,128,0,0,1,32,len(png),22)+png)
        exe=compile_pet(stage,temp/'body.pet',icon)
        checks=stage/'inspection'
        print('[3/3] Rendering previews and checking local interactions...',flush=True)
        run([exe,'--verify',checks],180)
        run([exe,'--window-test'],60)
        check=json.loads((checks/'checks.json').read_text(encoding='utf-8'))
        if check['skeleton_look']!=report['head_tracking'] or check['clip']!=(report['clip_samples']>0):
            raise RuntimeError('Runtime did not load the expected character capabilities.')
        report['window_test']=True
        report['character_icon']=True
        report['blender_version']=__import__('bpy').app.version_string
        (checks/'report.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
        for f in ('persona.md','Guide.txt'):
            shutil.copyfile(ASSETS/f,stage/f)
        with zipfile.ZipFile(stage/'Portable.zip','x',compression=zipfile.ZIP_DEFLATED) as z:
            for f in ('Pet.exe','persona.md','Guide.txt'):z.write(stage/f,f)
        if out.exists():raise FileExistsError('Another process created the destination. Please retry.')
        stage.rename(out)
    print('READY',out,flush=True)
    if report['warnings']:print('Please review:',', '.join(report['warnings']))
    if a.open_folder: os.startfile(str(out))

if __name__=='__main__':build()
