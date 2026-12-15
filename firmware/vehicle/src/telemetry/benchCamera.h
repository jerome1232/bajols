#pragma once

#if defined(BAJOLS_CAMERA_CS)
#include <BajolsMonitor.h>
#if !defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
#error "The Mini 2MP Plus requires the Mega bench profile."
#endif
namespace bajols {
namespace vehicle {
void BeginCamera(bcp::MonitoringRuntime& runtime);
void StepCamera(uint32_t now);
}
}
#endif
