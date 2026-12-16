/* Test FMU: requests a particular FMI status through Real input 0. */
#include "fmi2Functions.h"
#include <stdlib.h>

typedef struct { int status; double time; } Instance;
fmi2Component fmi2Instantiate(fmi2String name, fmi2Type type, fmi2String guid,
    fmi2String uri, const fmi2CallbackFunctions *callbacks, fmi2Boolean visible,
    fmi2Boolean logging) {
    return callbacks->allocateMemory(1, sizeof(Instance));
}
void fmi2FreeInstance(fmi2Component c) { free(c); }
fmi2Status fmi2SetupExperiment(fmi2Component c, fmi2Boolean td, fmi2Real tolerance,
    fmi2Real start, fmi2Boolean sd, fmi2Real stop) { ((Instance *)c)->time = start; return fmi2OK; }
fmi2Status fmi2EnterInitializationMode(fmi2Component c) { return fmi2OK; }
fmi2Status fmi2ExitInitializationMode(fmi2Component c) { return fmi2OK; }
fmi2Status fmi2Terminate(fmi2Component c) { return fmi2OK; }
fmi2Status fmi2SetReal(fmi2Component c, const fmi2ValueReference refs[], size_t n, const fmi2Real values[]) {
    if (n) ((Instance *)c)->status = (int)values[0];
    return fmi2OK;
}
fmi2Status fmi2GetReal(fmi2Component c, const fmi2ValueReference refs[], size_t n, fmi2Real values[]) {
    for (size_t i = 0; i < n; ++i) values[i] = ((Instance *)c)->time;
    return fmi2OK;
}
#ifdef TEST_SLOPES
fmi2Status fmi2SetRealInputDerivatives(fmi2Component c, const fmi2ValueReference refs[],
    size_t n, const fmi2Integer orders[], const fmi2Real values[]) {
    for (size_t i = 0; i < n; ++i)
        if (orders[i] != 1 || refs[i] != 3-i || values[i] != 1.5-(double)i) return fmi2Error;
    return (fmi2Status)((Instance *)c)->status;
}
#endif
fmi2Status fmi2DoStep(fmi2Component c, fmi2Real time, fmi2Real dt, fmi2Boolean no_rollback) {
    Instance *instance = c;
    if (instance->status <= fmi2Warning) instance->time = time + dt;
    return (fmi2Status)instance->status;
}
