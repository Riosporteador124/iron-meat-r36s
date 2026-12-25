"""First-run installer from original Iron Meat PC data, without bundled game/engine."""
import argparse
import gc
import hashlib
import json
import os
from pathlib import Path
import shutil
import signal
import sys
import zipfile

ROOT = Path(__file__).resolve().parent
TOOLS = ROOT / 'tools'
sys.path.insert(0,str(TOOLS))
from base_preparer import digest, write_atomic, status, patch_managed
import cleanup_sources as cleanup

VERSION = '6000.0.49f1'
ANDROID = 'https://download.unity3d.com/download_unity/840e0a9776d9/TargetSupportInstaller/UnitySetup-Android-Support-for-Editor-6000.0.49f1.exe'
EDITOR = 'https://download.unity3d.com/download_unity/840e0a9776d9/Windows64EditorInstaller/UnitySetup64-6000.0.49f1.exe'


def valid_tree(directory, hashes):
    return all((directory/name).is_file() and digest(directory/name)==pin for name,pin in hashes.items())


def ready(root, recipe, full=False):
    try:
        manifest_path = root / 'game/installed.json'
        state=json.loads(manifest_path.read_text(encoding='utf-8'))
        if state['recipe']!=recipe:return False
        transferred = False
        for name,row in state['files'].items():
            p=(root/'game'/name)
            if not p.resolve().is_relative_to((root/'game').resolve()) or p.is_symlink():return False
            st=p.stat()
            if st.st_size!=row['size']:return False
            timestamp_changed = st.st_mtime_ns != row['mtime_ns']
            if (full or timestamp_changed) and digest(p)!=row['sha256']:return False
            if timestamp_changed:
                row['mtime_ns'] = st.st_mtime_ns
                transferred = True
        if transferred and not full:
            write_atomic(manifest_path, json.dumps(state))
        return bool(state['files'])
    except (OSError,KeyError,TypeError,ValueError):return False


def original(root,work,manifest):
    candidates=[p.parent for p in (root/'gamedata').rglob('Iron Meat_Data') if p.is_dir()]
    if len(candidates)!=1:
        raise ValueError('Pon la carpeta original de Windows en gamedata: Iron Meat_Data y MonoBleedingEdge juntos.')
    source=candidates[0].resolve()
    if not source.is_relative_to((root/'gamedata').resolve()):raise ValueError('Ruta de origen fuera de gamedata.')
    extracted=work/'original'
    extracted.mkdir(exist_ok=True)
    for i,(relative,row) in enumerate(manifest['game'].items()):
        src=source/relative
        dst=extracted/relative
        if not src.resolve().is_relative_to(source) or src.is_symlink() or not src.is_file():
            raise ValueError('Falta el archivo original '+relative)
        if src.stat().st_size!=row['size'] or digest(src)!=row['sha256']:
            raise ValueError('La edicion de Windows no coincide: '+relative)
        if not dst.is_file() or digest(dst)!=row['sha256']:
            dst.parent.mkdir(parents=True,exist_ok=True)
            temp=dst.with_name(dst.name+'.next')
            shutil.copyfile(src,temp)
            temp.replace(dst)
        if i%16==0:status(2+int(16*i/len(manifest['game'])),'VERIFICANDO ORIGINALES',str(i)+' ARCHIVOS')
    return extracted/'Iron Meat_Data',source


def discard_preparation(root, work):
    if work.is_symlink() or not work.resolve().is_relative_to(root.resolve()):
        raise ValueError('Ruta temporal no valida.')
    if os.name == 'nt':
        # UnityPy closes some Windows file handles when its temporary objects are collected.
        gc.collect()
    try:
        shutil.rmtree(work)
    except OSError as error:
        if os.name != 'nt':
            raise
        print(f'Los datos ya están listos. Se reintentará limpiar la carpeta temporal al reabrir: {error}', flush=True)


def install(root,manifest):
    work=root/'.preparacion'
    if ready(root,manifest['recipe']):
        if cleanup.pending(root):
            if not ready(root,manifest['recipe'],full=True):raise ValueError('La instalacion requiere verificacion.')
            cleanup.finish(root,verified=True)
        if os.name=='nt' and work.is_dir():
            discard_preparation(root, work)
        status(100,'DATOS YA PREPARADOS','',1)
        return
    from pmunity import player,winbcl,android_data,textures,settings,audio,quality,unity_version
    from pmunity.job import Job
    from pmunity.shaders import step
    if work.is_symlink():raise ValueError('La preparacion no puede ser un enlace.')
    work.mkdir(exist_ok=True)
    used=sum(p.stat().st_size for p in work.rglob('*') if p.is_file() and not p.is_symlink())
    if shutil.disk_usage(root).free<max(256<<20,manifest['minimum_free_bytes']-used):
        raise ValueError('Espacio insuficiente para preparar esta edicion de Windows. Consulta VERSION REQUERIDA.txt.')
    data,original_root=original(root,work,manifest)
    consumed=[original_root/name for name in manifest['game']]
    if os.name=='posix':cleanup.store(root,cleanup.capture(root,consumed))
    if str(unity_version.of_data(str(data)))!=VERSION:raise ValueError('La copia debe usar Unity '+VERSION)
    official=work/'unity-player'
    if not valid_tree(official,manifest['unity']):
        status(22,'PREPARANDO MOTOR OFICIAL','REQUIERE INTERNET O MODULO OFICIAL LOCAL')
        local=root/'gamedata'/('UnitySetup-Android-Support-for-Editor-'+VERSION+'.exe')
        player.fetch(VERSION,str(official),installer=str(local) if local.is_file() else ANDROID)
        if not valid_tree(official,manifest['unity']):raise ValueError('El modulo oficial de Unity no coincide con la revision.')
        if local.is_file():consumed.append(local)
    bcl=work/'winbcl'
    if not valid_tree(bcl,manifest['winbcl']):
        status(27,'ADAPTANDO BIBLIOTECAS MONO','DESCARGANDO ARCHIVOS OFICIALES NECESARIOS')
        local=root/'gamedata'/('UnitySetup64-'+VERSION+'.exe')
        winbcl.supply(str(data),str(bcl),version=VERSION,installer=str(local) if local.is_file() else EDITOR,player=str(official))
        if not valid_tree(bcl,manifest['winbcl']):raise ValueError('Las bibliotecas Mono oficiales no coinciden con la revision.')
        if local.is_file():consumed.append(local)
    if os.name=='posix':cleanup.store(root,cleanup.capture(root,consumed))
    converted=work/'converted'
    config={'version':1,'textures':{'quality':'fast','mode':'search','block':[4,4],'sharp_block':[4,4],
        'scale':1.0,'keep_max':64,'mips':'keep','threads':2,'spill_mb':128},
        'settings':{'graphics_apis':[11],'mouse_events':False},
        'audio':{'pcm_budget_mb':16,'compressed_min_s':2.0,'resident_scenes':2},
        'quality':{'profile':'handheld','pixel_lights':0,'msaa':0,'shadow_resolution':1,'anisotropic':1,'soft_particles':False}}
    job=Job(str(data),str(converted),config)
    status(34,'CONVIRTIENDO SHADERS A GLES3','CADA ARCHIVO TERMINADO SE CONSERVA')
    hlslcc = TOOLS/'windows/pmhlslcc.exe' if os.name == 'nt' else TOOLS/'pmhlslcc'
    step.run(job,sources=('d3d11',),hlslcc=str(hlslcc),precision='highp')
    status(48,'OPTIMIZANDO TEXTURAS','ASTC SIN REDUCIR SU RESOLUCION')
    textures.CONVERTIBLE['DXT1']=True
    textures.run(job)
    status(66,'PREPARANDO AUDIO Y CONFIGURACION')
    settings.run(job)
    audio.run(job)
    quality.run(job)
    for src in data.rglob('*'):
        if not src.is_file():continue
        dst=converted/src.relative_to(data)
        if not dst.exists():
            dst.parent.mkdir(parents=True,exist_ok=True)
            shutil.copyfile(src,dst)
    status(74,'APLICANDO CONTROLES Y GUARDADO LOCAL')
    patched,helper=patch_managed(data,work,manifest)
    stage=work/'android'
    args=['--src',str(converted),'--pkg',str(official),'--out',str(stage),'--name','ironmeat',
          '--mono-etc',str(data.parent/'MonoBleedingEdge/etc'),'--package','com.portlandia.ironmeat',
          '--graphics-apis','11','--mt-rendering','on','--blit','never','--swappy','off',
          '--min-sdk','22','--min-gles','3.0','--pack','all']
    for p in sorted(bcl.glob('*.dll')):
        args+=['--managed-file',str(p)]
    args+=['--managed-file',str(patched),'--managed-file',str(helper)]
    status(81,'PREPARANDO PAQUETE LOCAL','LOS ORIGINALES NO SE MODIFICAN')
    android_data.main(args)
    output=stage/'zip'
    with zipfile.ZipFile(output/'ironmeat.apk') as apk:
        if apk.testzip():raise ValueError('El paquete generado esta incompleto.')
        for p in (patched,helper):
            if apk.read('assets/bin/Data/Managed/'+p.name)!=p.read_bytes():raise ValueError('Falta el parche de controles.')
    (output/'lib').mkdir(exist_ok=True)
    for p in official.rglob('*.so'):
        if p.parent.name=='armeabi-v7a':
            shutil.copyfile(p,output/'lib'/p.name)
            if p.name=='libmonobdwgc-2.0.so':shutil.copyfile(p,output/'lib/libmono.so')
    game=root/'game'
    if game.exists():raise ValueError('game existe pero no pasa la verificacion. Conserva saves y retira solo game para reinstalar.')
    files={}
    for p in output.rglob('*'):
        if p.is_file():
            st=p.stat()
            files[p.relative_to(output).as_posix()]={'size':st.st_size,'mtime_ns':st.st_mtime_ns,'sha256':digest(p)}
    write_atomic(output/'installed.json',json.dumps({'recipe':manifest['recipe'],'files':files}))
    output.rename(game)
    if cleanup.pending(root):
        if not ready(root,manifest['recipe'],full=True):raise ValueError('La instalacion no paso la verificacion final; se conservan los originales.')
        cleanup.finish(root,verified=True)
    # Generated preparation data only; originals and saves are outside this tree.
    discard_preparation(root, work)
    status(100,'INSTALACION COMPLETA','DATOS LISTOS PARA PORTS' if os.name == 'nt' else 'ABRIENDO IRON MEAT',1)


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--root',type=Path,default=ROOT)
    p.add_argument('--check',action='store_true')
    args=p.parse_args()
    root=args.root.resolve()
    manifest=json.loads((TOOLS/'inputs.json').read_text(encoding='utf-8'))
    if args.check:return 0 if ready(root,manifest['recipe']) and not cleanup.pending(root) else 4
    install(root,manifest)
    return 0


if __name__=='__main__':
    signal.signal(signal.SIGTERM,lambda *_:sys.exit(130))
    try:sys.exit(main())
    except Exception as e:
        status(0,'INSTALACION PENDIENTE',str(e).splitlines()[0],-1)
        sys.exit(2)
