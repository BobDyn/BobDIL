using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace BobDIL
{
    public sealed class FmuStepException : InvalidOperationException
    {
        public FmuStepException(string message) : base(message) { }
    }

    // Unity-independent managed boundary. All calls belong to the creating thread.
    public sealed class FmuSession : IDisposable
    {
        const string Library = "bobdil_fmi";
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr bd_open(string binary, string guid, string resourcesUri, StringBuilder error, int capacity);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern void bd_close(IntPtr h);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr bd_error(IntPtr h);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern double bd_time(IntPtr h);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern int bd_initialize(IntPtr h, double start, double tolerance);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern int bd_step(IntPtr h, double dt);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern int bd_set_real(IntPtr h, uint[] refs, double[] values, int count);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern int bd_set_input_slopes(IntPtr h, uint[] refs, double[] slopes, int count);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] static extern int bd_get_real(IntPtr h, uint[] refs, [Out] double[] values, int count);

        readonly Dictionary<string, XElement> variables = new Dictionary<string, XElement>();
        IntPtr handle;
        public double Time { get { EnsureOpen(); return bd_time(handle); } }
        public bool CanInterpolateInputs { get; }
        public string ModelName { get; }

        // Shared by the Garage and the driver. Inspection never loads a native library.
        internal static XElement ReadDescription(string directory)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 64000000 };
            XElement root;
            using (var reader = XmlReader.Create(Path.Combine(directory, "modelDescription.xml"), settings))
                root = XDocument.Load(reader).Root;
            var cs = root.Element("CoSimulation");
            if ((string)root.Attribute("fmiVersion") != "2.0" || cs == null)
                throw new NotSupportedException("Requires FMI 2.0 Co-Simulation.");
            if ((bool?)cs.Attribute("needsExecutionTool") == true ||
                (bool?)cs.Attribute("canRunAsynchronuously") == true ||
                (bool?)cs.Attribute("canBeInstantiatedOnlyOncePerProcess") == true)
                throw new NotSupportedException("Requires synchronous, restartable FMUs with no external execution tool.");
            string identifier = (string)cs.Attribute("modelIdentifier");
            if (string.IsNullOrEmpty(identifier) || !System.Text.RegularExpressions.Regex.IsMatch(identifier, @"^[A-Za-z_][A-Za-z_0-9]*$"))
                throw new InvalidDataException("Invalid FMU modelIdentifier.");
            if(string.IsNullOrWhiteSpace((string)root.Attribute("guid")) ||
               string.IsNullOrWhiteSpace((string)root.Attribute("modelName")) || root.Element("ModelVariables")==null)
                throw new InvalidDataException("Incomplete FMU description.");
            if(!File.Exists(Path.Combine(directory,"binaries","linux64",identifier+".so")))
                throw new InvalidDataException("This player requires a Linux x64 FMU.");
            return root;
        }

        public FmuSession(string directory)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux) || RuntimeInformation.ProcessArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("This prototype requires Linux x64.");
            directory = Path.GetFullPath(directory);
            var root=ReadDescription(directory);
            var cs=root.Element("CoSimulation");
            string identifier=(string)cs.Attribute("modelIdentifier");
            ModelName=(string)root.Attribute("modelName");
            CanInterpolateInputs=(bool?)cs.Attribute("canInterpolateInputs")??false;
            foreach (var v in root.Element("ModelVariables").Elements("ScalarVariable"))
                variables.Add((string)v.Attribute("name"), v);
            var error = new StringBuilder(2048);
            handle = bd_open(Path.Combine(directory, "binaries", "linux64", identifier + ".so"),
                (string)root.Attribute("guid"), new Uri(Path.Combine(directory, "resources") + Path.DirectorySeparatorChar).AbsoluteUri,
                error, error.Capacity);
            if (handle == IntPtr.Zero) throw new InvalidOperationException(error.ToString());
        }

        public bool HasReal(string name,string causality)
        {
            EnsureOpen();
            return variables.TryGetValue(name,out var variable) && variable.Element("Real")!=null
                && (string)variable.Attribute("causality")==causality;
        }

        public uint ResolveReal(string name, bool input = false)
        {
            EnsureOpen();
            if (!variables.TryGetValue(name, out var variable) || variable.Element("Real") == null)
                throw new ArgumentException("Missing Real variable: " + name);
            if (input && (string)variable.Attribute("causality") != "input")
                throw new ArgumentException("Variable is not an input: " + name);
            return uint.Parse((string)variable.Attribute("valueReference"), CultureInfo.InvariantCulture);
        }

        public void Initialize(double start = 0, double tolerance = 1e-6) { EnsureOpen(); Check(bd_initialize(handle, start, tolerance)); }
        public void Step(double dt)
        {
            EnsureOpen();
            if (bd_step(handle, dt) != 0)
                throw new FmuStepException(Marshal.PtrToStringAnsi(bd_error(handle)));
        }
        public void SetReal(uint[] refs, double[] values) { Validate(refs, values); Check(bd_set_real(handle, refs, values, refs.Length)); }
        public void SetInputSlopes(uint[] refs,double[] slopes)
        {
            Validate(refs,slopes);
            if(!CanInterpolateInputs) throw new NotSupportedException("FMU requires held inputs.");
            if(refs.Length<1 || refs.Length>3) throw new ArgumentException("Expected one to three driver inputs.");
            Check(bd_set_input_slopes(handle,refs,slopes,refs.Length));
        }
        public void GetReal(uint[] refs, double[] values) { Validate(refs, values); Check(bd_get_real(handle, refs, values, refs.Length)); }
        void Validate(uint[] refs, double[] values)
        {
            EnsureOpen();
            if (refs == null || values == null || refs.Length != values.Length) throw new ArgumentException("Array lengths must match.");
        }
        void EnsureOpen() { if (handle == IntPtr.Zero) throw new ObjectDisposedException(nameof(FmuSession)); }
        void Check(int result)
        {
            if (result != 0) throw new InvalidOperationException(Marshal.PtrToStringAnsi(bd_error(handle)));
        }
        public void Dispose()
        {
            if (handle == IntPtr.Zero) return;
            bd_close(handle);
            handle = IntPtr.Zero;
        }
    }
}
