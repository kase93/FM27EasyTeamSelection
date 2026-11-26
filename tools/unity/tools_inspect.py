import UnityPy, collections, sys
path = sys.argv[1]
env = UnityPy.load(path)
c = collections.Counter()
samples = {}
for obj in env.objects:
    t = obj.type.name
    c[t]+=1
    if t not in samples:
        try:
            d = obj.read()
            samples[t] = getattr(d,'m_Name', getattr(d,'name','?'))
        except Exception as e:
            samples[t] = 'ERR '+str(e)[:60]
print(path)
for k,v in c.most_common():
    print(f"  {k:28} {v:6}  e.g. {samples.get(k)}")
