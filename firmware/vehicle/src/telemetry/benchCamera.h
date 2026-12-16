#pragma once
#if defined(BAJOLS_CAMERA_CS) && defined(BAJOLS_CAMERA_VC0706)
#error "Select only one camera driver."
#endif

#if defined(BAJOLS_CAMERA_CS) || defined(BAJOLS_CAMERA_VC0706)
#include <BajolsMonitor.h>
#if !defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
#error "The camera requires the Mega bench profile."
#endif
namespace bajols {
namespace vehicle {
void BeginCamera(bcp::MonitoringRuntime& runtime);
void StepCamera(uint32_t now);
}
}
#endif
