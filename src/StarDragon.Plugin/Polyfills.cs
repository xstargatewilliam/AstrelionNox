// A DLL de interop UnityEngine.CoreModule declara um System.Runtime.CompilerServices.NullableAttribute incompleto
// (sem construtor). Ao compilar para .NET 6, o compilador escolhia esse e falhava com CS0656.
// Declarando versoes completas aqui, o compilador usa estas (as do proprio projeto tem prioridade).
#pragma warning disable CS0436
namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.All, AllowMultiple = false, Inherited = false)]
    internal sealed class NullableAttribute : Attribute
    {
        public readonly byte[] NullableFlags;
        public NullableAttribute(byte flag) { NullableFlags = new[] { flag }; }
        public NullableAttribute(byte[] flags) { NullableFlags = flags; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Delegate | AttributeTargets.Interface | AttributeTargets.Method | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
    internal sealed class NullableContextAttribute : Attribute
    {
        public readonly byte Flag;
        public NullableContextAttribute(byte flag) { Flag = flag; }
    }
}
#pragma warning restore CS0436
