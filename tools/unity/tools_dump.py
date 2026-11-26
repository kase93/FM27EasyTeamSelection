import UnityPy, sys, json
G="C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/fm_Data/StreamingAssets/aa/StandaloneWindows64"
bundle, want = sys.argv[1], sys.argv[2]
env=UnityPy.load(G+"/"+bundle)
for obj in env.objects:
    if obj.type.name!="MonoBehaviour": continue
    d=obj.read(check_read=False)
    if d.m_Name!=want: continue
    print("script:", obj.read_typetree().__class__)
    tt=obj.read_typetree()
    print(json.dumps(tt, indent=1, default=str)[:4000])
