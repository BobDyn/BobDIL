/* Small synchronous FMI 2.0 Co-Simulation host. One owner thread per instance. */
#include "fmi2/fmi2FunctionTypes.h"
#include <dlfcn.h>
#include <math.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef struct {
    void *library;
    fmi2Component component;
    fmi2CallbackFunctions callbacks;
    fmi2FreeInstanceTYPE *free_instance;
    fmi2SetupExperimentTYPE *setup;
    fmi2EnterInitializationModeTYPE *enter_init;
    fmi2ExitInitializationModeTYPE *exit_init;
    fmi2TerminateTYPE *terminate;
    fmi2SetRealTYPE *set_real;
    fmi2SetRealInputDerivativesTYPE *set_input_derivatives;
    fmi2GetRealTYPE *get_real;
    fmi2DoStepTYPE *step;
    double time;
    int running, failed;
    char error[2048];
} Host;

static void logger(void *env, const char *instance, fmi2Status status,
                   const char *category, const char *message, ...) {
    (void)instance; (void)category;
    Host *h = env;
    if (h && status >= fmi2Warning) {
        va_list args;
        va_start(args, message);
        vsnprintf(h->error, sizeof(h->error), message, args);
        va_end(args);
    }
}

const char *bd_error(Host *h) { return h ? h->error : "No FMU instance"; }
double bd_time(Host *h) { return h ? h->time : 0; }

void bd_close(Host *h) {
    if (!h) return;
    if (h->component) {
        if (h->running && !h->failed) h->terminate(h->component);
        h->free_instance(h->component);
    }
    if (h->library) dlclose(h->library);
    free(h);
}

/* Errors during opening are copied into the caller's buffer. */
Host *bd_open(const char *binary, const char *guid, const char *resources_uri,
              char *error, int capacity) {
    Host *h = calloc(1, sizeof(*h));
    if (!h) {
        if (error && capacity > 0) snprintf(error, capacity, "Allocation failed");
        return NULL;
    }
    h->library = dlopen(binary, RTLD_NOW | RTLD_LOCAL);
    if (!h->library) {
        snprintf(h->error, sizeof(h->error), "%s", dlerror());
        goto fail;
    }
#define LOAD(field, symbol) do { \
    *(void **)(&h->field) = dlsym(h->library, symbol); \
    if (!h->field) { snprintf(h->error, sizeof(h->error), "Missing %s", symbol); goto fail; } \
} while (0)
    LOAD(free_instance, "fmi2FreeInstance");
    LOAD(setup, "fmi2SetupExperiment");
    LOAD(enter_init, "fmi2EnterInitializationMode");
    LOAD(exit_init, "fmi2ExitInitializationMode");
    LOAD(terminate, "fmi2Terminate");
    LOAD(set_real, "fmi2SetReal");
    LOAD(get_real, "fmi2GetReal");
    LOAD(step, "fmi2DoStep");
    /* Older zero-order-hold exports can omit this optional entry point. */
    *(void **)(&h->set_input_derivatives) = dlsym(h->library, "fmi2SetRealInputDerivatives");
#undef LOAD
    fmi2InstantiateTYPE *instantiate = (fmi2InstantiateTYPE *)dlsym(h->library, "fmi2Instantiate");
    if (!instantiate) { snprintf(h->error, sizeof(h->error), "Missing fmi2Instantiate"); goto fail; }
    h->callbacks = (fmi2CallbackFunctions){logger, calloc, free, NULL, h};
    h->component = instantiate("BobDIL", fmi2CoSimulation, guid, resources_uri,
                               &h->callbacks, fmi2False, fmi2False);
    if (!h->component) {
        if (!h->error[0]) snprintf(h->error, sizeof(h->error), "FMU instantiation failed");
        goto fail;
    }
    return h;
fail:
    if (error && capacity > 0) snprintf(error, capacity, "%s", h->error);
    bd_close(h);
    return NULL;
}

static int status(Host *h, fmi2Status s, const char *operation) {
    if (s <= fmi2Warning) return 0;
    char detail[1024];
    snprintf(detail, sizeof(detail), "%.1023s", h->error);
    snprintf(h->error, sizeof(h->error), "%s returned FMI status %d: %s", operation, s, detail);
    h->failed = 1; /* Discard/pending are not successful synchronous steps. */
    return -1;
}

int bd_initialize(Host *h, double start, double tolerance) {
    if (!h || h->running || h->failed) return -1;
    if (!isfinite(start) || !isfinite(tolerance) || tolerance <= 0) {
        snprintf(h->error, sizeof(h->error), "Invalid start time or tolerance"); return -1;
    }
    if (status(h, h->setup(h->component, 1, tolerance, start, 0, 0), "SetupExperiment") ||
        status(h, h->enter_init(h->component), "EnterInitializationMode") ||
        status(h, h->exit_init(h->component), "ExitInitializationMode")) return -1;
    h->time = start;
    h->running = 1;
    return 0;
}

int bd_set_real(Host *h, const unsigned int *refs, const double *values, int count) {
    if (!h || h->failed || count < 0 || (count && (!refs || !values))) return -1;
    for (int i = 0; i < count; ++i) if (!isfinite(values[i])) {
        snprintf(h->error, sizeof(h->error), "Non-finite Real input"); return -1;
    }
    return status(h, h->set_real(h->component, refs, (size_t)count, values), "SetReal");
}

int bd_set_input_slopes(Host *h, const unsigned int *refs, const double *slopes, int count) {
    static const fmi2Integer first_order[3] = {1, 1, 1};
    if (!h || !h->running || h->failed || !refs || !slopes || count < 1 || count > 3) return -1;
    if (!h->set_input_derivatives) {
        snprintf(h->error, sizeof(h->error), "FMU lacks fmi2SetRealInputDerivatives");
        return -1;
    }
    for (int i = 0; i < count; ++i) if (!isfinite(slopes[i])) {
        snprintf(h->error, sizeof(h->error), "Non-finite input slope");
        return -1;
    }
    return status(h, h->set_input_derivatives(h->component, refs, (size_t)count,
                  first_order, slopes), "SetRealInputDerivatives");
}

int bd_get_real(Host *h, const unsigned int *refs, double *values, int count) {
    if (!h || h->failed || count < 0 || (count && (!refs || !values))) return -1;
    return status(h, h->get_real(h->component, refs, (size_t)count, values), "GetReal");
}

int bd_step(Host *h, double dt) {
    if (!h || !h->running || h->failed) return -1;
    if (!isfinite(dt) || dt <= 0 || !isfinite(h->time + dt) || h->time + dt <= h->time) {
        snprintf(h->error, sizeof(h->error), "Invalid communication step"); return -1;
    }
    if (status(h, h->step(h->component, h->time, dt, fmi2True), "DoStep")) return -1;
    h->time += dt;
    return 0;
}
