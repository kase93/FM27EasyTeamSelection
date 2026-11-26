import UnityPy, sys, glob, os
G="C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/fm_Data/StreamingAssets/aa/StandaloneWindows64"
needles=[n.lower() for n in sys.argv[1:]]
files=sorted(glob.glob(G+"/ui-*.bundle"))
for f in files:
    env=UnityPy.load(f)
    for obj in env.objects:
        try:
            raw=obj.get_raw_data()
        except Exception:
            continue
        low=raw.lower()
        hits=[n for n in needles if n.encode() in low]
        if hits:
            name='?'
            try: name=obj.read().m_Name
            except Exception: pass
            print(os.path.basename(f), obj.type.name, name, hits)
