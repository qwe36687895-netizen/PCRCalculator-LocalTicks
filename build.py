"""Materialize the pinned source tree, build Windows x64 servers and run tests."""
from pathlib import Path, PurePosixPath
from urllib.request import urlretrieve
import zipfile,hashlib,subprocess,sys,shutil,os,re
ROOT=Path(__file__).resolve().parent
COMMIT='a626800d2b038879621e987f128d2859c44124cf'
PREFIX='PCRCalculator-'+COMMIT+'/'
SOURCE='https://codeload.github.com/cc004/PCRCalculator/zip/'+COMMIT
def run(*args,cwd=ROOT):
    subprocess.run(list(map(str,args)),cwd=cwd,check=True)
def materialize(archive,dest):
    if dest.exists(): raise RuntimeError('Use a fresh checkout or move aside '+str(dest))
    with zipfile.ZipFile(archive) as z:
        assert z.comment.decode()==COMMIT
        assert z.read(PREFIX+'LICENSE').replace(b'\r\n',b'\n')==(ROOT/'LICENSE').read_bytes().replace(b'\r\n',b'\n')
        for entry in z.infolist():
            name=entry.filename
            if entry.is_dir() or not name.startswith(PREFIX): continue
            r=name[len(PREFIX):]
            if not (r in ('LICENSE','README.md','Assets/Plugins/x64/sqlite3.dll') or
                    r.startswith(('PCRCalculatorServer/','Assets/StreamingAssets/')) or
                    (r.endswith('.cs') and r.startswith(('Assets/Spine/','Assets/Scrips/')))):continue
            to=(dest/PurePosixPath(r)).resolve()
            if dest.resolve() not in to.parents:raise ValueError(r)
            to.parent.mkdir(exist_ok=True,parents=True)
            with z.open(entry) as src,to.open('xb') as out:shutil.copyfileobj(src,out)
def prepare(archive):
    base=ROOT/'base'; engine=ROOT/'engine'
    if base.exists() or engine.exists():raise RuntimeError('Build in a fresh checkout')
    materialize(archive,base)
    shutil.copytree(base,engine)
    patch=ROOT/'localticks.patch'
    for name in re.findall('^--- a/(.+)$',patch.read_text(encoding='utf-8'),re.M):
        file=(engine/name).resolve()
        if engine.resolve() not in file.parents:raise ValueError(name)
        file.write_bytes((file.read_text(encoding='utf-8-sig').rstrip('\n')+'\n').encode('utf-8'))
    run('git','-c','apply.whitespace=nowarn','apply','--no-index','--verbose',patch,cwd=engine)
    if '[LocalTicks 2]' not in (engine/'PCRCalculatorServer/ThreadController.cs').read_text(encoding='utf-8-sig'):
        raise RuntimeError('LocalTicks changes were not applied')
    for src in (ROOT/'server').iterdir():
        if src.is_file():shutil.copyfile(src,engine/'PCRCalculatorServer'/src.name)
def build():
    out=ROOT/'bin'
    opts=['-c','Release','-r','win-x64','-p:NuGetAudit=false','-p:PublishSingleFile=true',
          '-p:IncludeNativeLibrariesForSelfExtract=true','-p:PublishTrimmed=false','-p:DebugType=None','-p:DebugSymbols=false']
    for name in ('upstream','standard','blue'):
        proj=ROOT/('base' if name=='upstream' else 'engine')/'PCRCalculatorServer/PCRCalculatorServer.csproj'
        blue=name=='blue'
        info=('2.11.1+'+COMMIT if name=='upstream' else '2.11.1-tick.2'+('-blue' if blue else '')+'+'+COMMIT[:8])
        args=opts+['-o',out/name,'--self-contained',str(not blue).lower(),'-p:RuntimeFrameworkVersion='+('8.0.6' if blue else '8.0.34'),
                   '-p:Version='+('2.11.1' if name=='upstream' else '2.11.1-tick.2'),'-p:InformationalVersion='+info]
        if name!='upstream':args+=['-p:FileVersion=2.11.1.2','-p:AssemblyVersion=2.11.1.0']
        if blue: args+=['-p:DefineConstants=NO_CRIT_EVENT%3BNO_PROB_EVENT%3BREDUCE_ANALYSE%3BENABLE_THREADING']
        run('dotnet','publish',proj,*args)
    for test in ('tests/TickChecks.csproj','direction/Direction.csproj'):
        run('dotnet','run','--project',test,'-c','Release')
    digest=hashlib.sha256((out/'standard/PCRCalculatorServer.exe').read_bytes()).hexdigest().upper()
    text=(ROOT/'selector/Switch.cs').read_text(encoding='utf-8').replace('BUILD_HASH',digest)
    (out/'Switch.cs').write_text(text,encoding='utf-8')
    run(Path(os.environ['SystemRoot'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe',
        '/nologo','/optimize+','/codepage:65001','/out:'+str(out/'Switch.exe'),out/'Switch.cs')
if __name__=='__main__':
    os.environ['DOTNET_CLI_TELEMETRY_OPTOUT']='1'
    if '--build-only' not in sys.argv:
        archive=Path(sys.argv[1]).resolve() if len(sys.argv)>1 else ROOT/'upstream.zip'
        if not archive.exists():urlretrieve(SOURCE,archive)
        prepare(archive)
    build()
