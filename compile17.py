import os, subprocess, sys, glob

root = os.path.dirname(os.path.abspath(__file__))

# --- 路径解析：优先环境变量，其次自动探测，最后回退到本机默认 ---
def pick(env_name, candidates, default):
    v = os.environ.get(env_name)
    if v and os.path.exists(v):
        return v
    for c in candidates:
        if c and os.path.exists(c):
            return c
    return default

game = pick('RIMWORLD_DIR', [
    r'D:\SteamLibrary\steamapps\common\RimWorld',
    r'C:\Program Files (x86)\Steam\steamapps\common\RimWorld',
    r'C:\Program Files\Steam\steamapps\common\RimWorld',
], r'D:\SteamLibrary\steamapps\common\RimWorld')

compiler = pick('CSC_DLL', [
    r'E:\0deepseek隔离工作区\ai-rimworld\Mods\AICoopCompanion\Development\packages\compilers\tasks\netcore\bincore\csc.dll',
], r'E:\0deepseek隔离工作区\ai-rimworld\Mods\AICoopCompanion\Development\packages\compilers\tasks\netcore\bincore\csc.dll')

harmony = os.environ.get('HARMONY_DLL', '')
if not harmony or not os.path.exists(harmony):
    # 自动探测工坊里最新的 Harmony 1.7 程序集
    hits = glob.glob(r'D:\SteamLibrary\steamapps\workshop\content\294100\2009463077\*\Assemblies\0Harmony.dll') \
         + glob.glob(r'C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\2009463077\*\Assemblies\0Harmony.dll')
    harmony = hits[-1] if hits else r''

out = os.path.join(root, r'1.7\Assemblies\RimCompanion.dll')
os.makedirs(os.path.dirname(out), exist_ok=True)

refs = [os.path.join(game, 'Assembly-CSharp.dll'), os.path.join(game, 'UnityStubs.dll')]
if harmony:
    refs.append(harmony)
for name in ('mscorlib.dll','netstandard.dll','System.Private.CoreLib.dll','System.Runtime.dll','System.Collections.dll','System.Linq.dll','System.Linq.Expressions.dll','System.Threading.dll','System.Threading.Thread.dll','System.Text.RegularExpressions.dll','System.Text.Json.dll','System.Memory.dll','System.Reflection.dll','System.Reflection.Emit.dll','System.Reflection.Emit.ILGeneration.dll','System.Reflection.Emit.Lightweight.dll','System.Reflection.Primitives.dll','System.Runtime.InteropServices.dll','System.Diagnostics.StackTrace.dll','System.Collections.Concurrent.dll','System.Console.dll','System.Xml.ReaderWriter.dll','System.Xml.XDocument.dll','System.Xml.XPath.dll'):
    p = os.path.join(game, name)
    if os.path.exists(p): refs.append(p)
for p in glob.glob(os.path.join(game, 'System.Net*.dll')):
    refs.append(p)
for name in ('System.Private.Uri.dll', 'System.Collections.Specialized.dll', 'System.ComponentModel.Primitives.dll'):
    p = os.path.join(game, name)
    if os.path.exists(p): refs.append(p)

sources = glob.glob(os.path.join(root, 'Source', '*.cs'))
cmd = ['dotnet', compiler, '/noconfig', '/target:library', '/langversion:latest', '/out:' + out]
cmd += ['/reference:' + p for p in refs]
cmd += sources
print('Compiling', len(sources), 'sources ->', out)
print('game =', game)
print('harmony =', harmony or '(未找到!)')
p = subprocess.run(cmd, capture_output=True, text=True, encoding='utf-8', errors='replace')
print(p.stdout[-8000:])
print(p.stderr[-8000:])
print('exit', p.returncode)
sys.exit(p.returncode)
