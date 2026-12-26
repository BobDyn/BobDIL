"""ctypes interface to the native BobDIL FMI host."""

import ctypes as C


def load_host(path):
    """Load the local plugin and bind its public C entry points."""
    plugin = C.CDLL(str(path))
    handle, string, real, count = C.c_void_p, C.c_char_p, C.c_double, C.c_int
    signatures = {
        'bd_open': (handle, [string, string, string, string, count]),
        'bd_close': (None, [handle]),
        'bd_error': (string, [handle]),
        'bd_time': (real, [handle]),
        'bd_initialize': (count, [handle, real, real]),
        'bd_step': (count, [handle, real]),
    }
    for name in ('bd_get_real', 'bd_set_real', 'bd_set_input_slopes'):
        signatures[name] = (count, [handle, C.POINTER(C.c_uint32), C.POINTER(real), count])
    for name, (result, args) in signatures.items():
        fn = getattr(plugin, name)
        fn.restype, fn.argtypes = result, args
    return plugin
