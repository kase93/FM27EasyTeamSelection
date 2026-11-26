using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

// Lector de metadatos de las DLL de interop del juego (sin cargar el ensamblado).
// Uso:
//   dotnet run --project tools/reflect -- <dll> <tipo> [<tipo> ...]
//   dotnet run --project tools/reflect -- <dll> --find <subcadena>
//
// Imprime: tipo base, interfaces, campos y firmas de métodos del tipo pedido.

var dll = args.Length > 0 ? args[0] : "plugin/lib/interop/Assembly-CSharp.dll";
var rest = args.Skip(1).ToArray();

using var fs = File.OpenRead(dll);
using var pe = new PEReader(fs);
var md = pe.GetMetadataReader();

string Name(EntityHandle h)
{
    switch (h.Kind)
    {
        case HandleKind.TypeDefinition:
        {
            var td = md.GetTypeDefinition((TypeDefinitionHandle)h);
            var ns = md.GetString(td.Namespace);
            var n = md.GetString(td.Name);
            return ns.Length == 0 ? n : ns + "." + n;
        }
        case HandleKind.TypeReference:
        {
            var tr = md.GetTypeReference((TypeReferenceHandle)h);
            var ns = md.GetString(tr.Namespace);
            var n = md.GetString(tr.Name);
            return ns.Length == 0 ? n : ns + "." + n;
        }
        case HandleKind.TypeSpecification:
        {
            var ts = md.GetTypeSpecification((TypeSpecificationHandle)h);
            var blob = md.GetBlobReader(ts.Signature);
            return DecodeType(blob);
        }
        default:
            return h.Kind.ToString();
    }
}

string DecodeType(BlobReader br)
{
    var code = br.ReadSignatureTypeCode();
    switch (code)
    {
        case SignatureTypeCode.Boolean: return "bool";
        case SignatureTypeCode.Byte: return "byte";
        case SignatureTypeCode.SByte: return "sbyte";
        case SignatureTypeCode.Char: return "char";
        case SignatureTypeCode.Int16: return "short";
        case SignatureTypeCode.UInt16: return "ushort";
        case SignatureTypeCode.Int32: return "int";
        case SignatureTypeCode.UInt32: return "uint";
        case SignatureTypeCode.Int64: return "long";
        case SignatureTypeCode.UInt64: return "ulong";
        case SignatureTypeCode.Single: return "float";
        case SignatureTypeCode.Double: return "double";
        case SignatureTypeCode.String: return "string";
        case SignatureTypeCode.Object: return "object";
        case SignatureTypeCode.Void: return "void";
        case SignatureTypeCode.IntPtr: return "IntPtr";
        case SignatureTypeCode.UIntPtr: return "UIntPtr";
        case SignatureTypeCode.TypeHandle:
        {
            var h = br.ReadTypeHandle();
            return Name(h);
        }
        case SignatureTypeCode.GenericTypeInstance:
        {
            var inner = DecodeType(br);
            var argc = br.ReadCompressedInteger();
            var parts = new List<string>();
            for (var i = 0; i < argc; i++) parts.Add(DecodeType(br));
            return inner + "<" + string.Join(", ", parts) + ">";
        }
        case SignatureTypeCode.SZArray:
            return DecodeType(br) + "[]";
        case SignatureTypeCode.Array:
        {
            var el = DecodeType(br);
            br.ReadCompressedInteger(); // rank
            br.ReadCompressedInteger(); // sizes
            br.ReadCompressedInteger(); // lower bounds
            return el + "[,]";
        }
        case SignatureTypeCode.Pointer:
            return DecodeType(br) + "*";
        case SignatureTypeCode.ByReference:
            return DecodeType(br) + "&";
        case SignatureTypeCode.GenericTypeParameter:
            return "T";
        case SignatureTypeCode.GenericMethodParameter:
            return "M";
        default:
            return "<" + code + ">";
    }
}

string MethodSignature(MethodDefinition m)
{
  try {
    var sb = new StringBuilder();
    var blob = md.GetBlobReader(m.Signature);
    var header = new SignatureHeader(blob.ReadByte());
    if (header.IsGeneric)
    {
        var gcount = blob.ReadCompressedInteger();
        for (var i = 0; i < gcount; i++) blob.ReadCompressedInteger();
    }
    var paramCount = blob.ReadCompressedInteger();
    var ret = DecodeType(blob);
    sb.Append(ret).Append(' ').Append(md.GetString(m.Name)).Append('(');

    var paramTypes = new List<string>();
    for (var i = 0; i < paramCount; i++)
    {
        if (blob.RemainingBytes == 0) { paramTypes.Add("<trunc>"); break; }
        try { paramTypes.Add(DecodeType(blob)); }
        catch (Exception e) { paramTypes.Add("<err " + e.GetType().Name + ">"); break; }
    }
    sb.Append(string.Join(", ", paramTypes)).Append(')');
    return sb.ToString();
  } catch (Exception e) { return "<sig-error " + e.GetType().Name + ">"; }
}

List<TypeDefinitionHandle> FindTypes(string query, bool substring)
{
    var hits = new List<TypeDefinitionHandle>();
    foreach (var h in md.TypeDefinitions)
    {
        var name = Name(h);
        if (substring ? name.Contains(query, StringComparison.OrdinalIgnoreCase) : name == query)
            hits.Add(h);
    }
    return hits;
}

void DumpType(TypeDefinitionHandle handle)
{
    var td = md.GetTypeDefinition(handle);
    Console.WriteLine("=== " + Name(handle));
    Console.WriteLine("    base: " + (td.BaseType.IsNil ? "<none>" : Name(td.BaseType)));
    var ifaces = td.GetInterfaceImplementations()
        .Select(i => Name(md.GetInterfaceImplementation(i).Interface))
        .ToList();
    if (ifaces.Count > 0) Console.WriteLine("    implements: " + string.Join(", ", ifaces));

    foreach (var fh in td.GetFields())
    {
        var f = md.GetFieldDefinition(fh);
        var blob = md.GetBlobReader(f.Signature);
        var attrs = f.Attributes;
        var vis = attrs.HasFlag(System.Reflection.FieldAttributes.Public) ? "public"
                : attrs.HasFlag(System.Reflection.FieldAttributes.Private) ? "private" : "other";
        if (blob.RemainingBytes == 0) continue;
        var fname = md.GetString(f.Name);
        if (fname.StartsWith("Native")) continue;
        try { Console.WriteLine($"    field {vis} {DecodeType(blob)} {md.GetString(f.Name)}"); } catch { }
    }

    foreach (var mh in td.GetMethods())
    {
        var m = md.GetMethodDefinition(mh);
        var attrs = m.Attributes;
        var vis = attrs.HasFlag(System.Reflection.MethodAttributes.Public) ? "public"
                : attrs.HasFlag(System.Reflection.MethodAttributes.Private) ? "private" : "other";
        var stat = attrs.HasFlag(System.Reflection.MethodAttributes.Static) ? "static " : "";
        try { Console.WriteLine($"    method {vis} {stat}{MethodSignature(m)}"); } catch { }
    }
}

if (rest.Length == 2 && rest[0] == "--find")
{
    foreach (var h in FindTypes(rest[1], substring: true)) DumpType(h);
    return;
}

foreach (var q in rest)
{
    var hits = FindTypes(q, substring: false);
    if (hits.Count == 0) { Console.WriteLine("no encontrado: " + q); continue; }
    foreach (var h in hits) DumpType(h);
}
