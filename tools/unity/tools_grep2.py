import UnityPy, sys, glob, os
G="C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/fm_Data/StreamingAssets/aa/StandaloneWindows64"
needles=[n.encode() for n in sys.argv[1:]]
pats = sys.argv[0:0]
files=sorted(glob.glob(G+"/ui-*.bundle"))
for f in files:
    env=UnityPy.load(f)
    for obj in env.objects:
        try: raw=obj.get_raw_data()
        except Exception: continue
        hit=[n for n in needles if n in raw]
        if hit:
            name='?'
            try: name=obj.read().m_Name
            except Exception: pass
            print(os.path.basename(f), obj.type.name, name, [h.decode() for h in hit])
