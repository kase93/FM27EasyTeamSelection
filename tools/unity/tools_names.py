import UnityPy, sys
for path in sys.argv[1:]:
    env = UnityPy.load(path)
    print("==", path.split('/')[-1])
    for obj in env.objects:
        if obj.type.name == "MonoBehaviour":
            try:
                d = obj.read()
                print("  ", getattr(d,'m_Name','?'))
            except Exception as e:
                print("   ERR", e)
