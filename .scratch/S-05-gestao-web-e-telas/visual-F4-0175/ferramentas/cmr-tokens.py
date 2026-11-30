# Lists CSS custom properties that are used but never defined. Runs from any folder.
import re,glob,os
os.chdir(os.path.join(os.path.dirname(os.path.abspath(__file__)),'../../../../frontend'))
files=glob.glob('design-system/src/**/*.css',recursive=True)+glob.glob('app/src/**/*.css',recursive=True)
defined=set(); used={}
for f in files:
    t=open(f).read()
    defined|=set(re.findall(r'(--[a-z0-9-]+)\s*:',t))
    for m in re.finditer(r'var\((--[a-z0-9-]+)(\s*,)?',t):
        used.setdefault(m.group(1),[]).append((f,t[:m.start()].count('\n')+1,bool(m.group(2))))
for f in glob.glob('app/src/**/*.tsx',recursive=True)+glob.glob('design-system/src/**/*.tsx',recursive=True):
    t=open(f).read(); defined|=set(re.findall(r'["\'](--[a-z0-9-]+)["\']',t))
print(len(files),"css files;",len(used),"vars used")
for k,v in used.items():
    if k not in defined: print("UNDEFINED",k,v[:8])
