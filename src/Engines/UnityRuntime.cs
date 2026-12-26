using System.Collections.Generic;

namespace PCEngine
{
    /// <summary>
    /// What a Unity trainer needs from the game's scripting runtime (IL2CPP or Mono): classes, fields, methods and statics
    /// by name. Field offsets count from the start of the object, as both runtimes report them.
    /// </summary>
    public abstract class UnityRuntime
    {
        /// <summary>A class by its full name ("Namespace.Name"; nested classes "Outer/Inner"), 0 when missing.</summary>
        public abstract long Class(string full, string assembly = "Assembly-CSharp");
        /// <summary>A field's offset inside its object (-1 when missing).</summary>
        public abstract int Field(long klass, string name);
        /// <summary>The native code of a method (argc -1: any overload), 0 when missing.</summary>
        public abstract long Method(long klass, string name, int argc = -1);
        /// <summary>The native code of every overload of a method with argc arguments, optionally only those whose first
        /// parameter is of type param0 (e.g. "System.String"). IL2CPP; elsewhere the first overload only.</summary>
        public virtual long[] Methods(long klass, string name, int argc, string param0 = null)
        {
            var m = Method(klass, name, argc);
            return m == 0 ? new long[0] : new[] { m };
        }
        /// <summary>The address of a static field, 0 when missing.</summary>
        public abstract long StaticAddress(long klass, string name);
        /// <summary>The value (8 bytes) of a static field or enum constant.</summary>
        public abstract long Static(long klass, string name);
        /// <summary>A zero-ended UTF-8 string in the game's memory, kept for the session.</summary>
        public abstract long Text(string s);
        /// <summary>A managed string object, kept alive for the session (for string arguments).</summary>
        public abstract long String(string s);
        /// <summary>The System.Type object of a class (for Unity's FindObjectsOfType and the like).</summary>
        public abstract long TypeObject(long klass);
        /// <summary>Every class of an assembly with its fields and methods, to a text file.</summary>
        public abstract int Dump(string path, string assembly = "Assembly-CSharp");
        public abstract List<string> Assemblies();
        /// <summary>The runner that calls game code on its main thread.</summary>
        public abstract MainThread NewMainThread();
        internal abstract long[] Batch(IEnumerable<(string fn, long[] args)> calls);
        internal abstract List<long>[] Members(long[] ks, string fn);
        internal abstract bool Has(string fn);
        /// <summary>The images of every loaded assembly, with their names.</summary>
        internal abstract List<(long image, string name)> Images();

        public static UnityRuntime For(Proc p) => Il2Cpp.Is(p) ? (UnityRuntime)new Il2Cpp(p) : Mono.Is(p) ? new Mono(p) : null;
    }
}
