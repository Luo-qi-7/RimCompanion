import os, subprocess, sys, glob

root = os.path.dirname(os.path.abspath(__file__))
game = r'D:\SteamLibrary\steamapps\common\RimWorld'
dev = r'E:\0deepseek隔离工作区\ai-rimworld\Mods\AICoopCompanion\Development'
compiler = os.path.join(dev, r'packages\compilers\tasks\net472\csc.exe')
harmony = os.path.join(dev, r'packages\harmony\lib\net472\0Harmony.dll')
fw = os.path.join(dev, r'packages\net471\build\.NETFramework\v4.7.1')
managed = os.path.join(game, r'RimWorldWin64_Data\Managed')
refs = [
    os.path.join(managed, 'Assembly-CSharp.dll'),
    os.path.join(managed, 'UnityEngine.CoreModule.dll'),
    os.path.join(managed, 'UnityEngine.IMGUIModule.dll'),
    os.path.join(managed, 'UnityEngine.TextRenderingModule.dll'),
    os.path.join(managed, 'UnityEngine.InputLegacyModule.dll'),
    os.path.join(managed, 'UnityEngine.JSONSerializeModule.dll'),
    os.path.join(managed, 'netstandard.dll'),
    harmony,
    os.path.join(fw, 'mscorlib.dll'),
    os.path.join(fw, 'System.dll'),
    os.path.join(fw, 'System.Core.dll'),
    os.path.join(fw, 'System.Xml.dll'),
]
out = os.path.join(root, r'1.6\Assemblies\RimCompanion.dll')
sources = glob.glob(os.path.join(root, 'Source', '*.cs'))
cmd = [compiler, '/noconfig', '/target:library', '/langversion:latest', '/out:' + out]
cmd += ['/reference:' + p for p in refs]
cmd += sources
print('Compiling', len(sources), 'sources ->', out)
p = subprocess.run(cmd, capture_output=True, text=True, encoding='utf-8', errors='replace')
print(p.stdout[-4000:])
print(p.stderr[-4000:])
print('exit', p.returncode)
sys.exit(p.returncode)
