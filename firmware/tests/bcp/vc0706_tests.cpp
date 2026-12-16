#include <cassert>
#include <deque>
#include <vector>
#include "../../vehicle/src/telemetry/vc0706.h"

struct Port {
  std::deque<uint8_t> rx;
  std::vector<uint8_t> tx;
  int availableForWrite() { return 63; }
  void write(const uint8_t* data, size_t n) { tx.assign(data, data + n); }
  int read() {
    if (rx.empty()) return -1;
    int value = rx.front();
    rx.pop_front();
    return value;
  }
  void Ack(uint8_t command) {
    assert(tx.at(2) == command);
    rx.insert(rx.end(), {0x76, 0, command, 0, uint8_t(command == 0x34 ? 4 : 0)});
  }
};

int main() {
  Port port;
  bajols::vehicle::Vc0706<Port> camera(port);
  bajols::bcp::PhotoChunk out{};
  for (uint8_t size = 0; size < 3; ++size) {
    camera.Reset();
    bajols::bcp::PhotoRequest request{1, 0, size};
    assert(!camera.Read(request, 0, out));
    camera.Step(60);
    port.Ack(0x36);
    assert(port.tx.back() == 3);
    camera.Step(70);
    port.Ack(0x31);
    assert(port.tx.back() == (2 - size) * 17);
    camera.Step(80);
    camera.Step(330);
    port.Ack(0x36);
    assert(port.tx.back() == 0);
    camera.Step(340);
    port.Ack(0x34);
    port.rx.insert(port.rx.end(), {0, 0, 0, 88});
    camera.Step(350);
    assert(port.tx.at(13) == 84);
    port.Ack(0x32);
    port.rx.insert(port.rx.end(), 84, 42);
    port.Ack(0x32);
    camera.Step(360);
    assert(!camera.Read(request, 360, out));
    camera.Step(370);
    assert(camera.Read(request, 370, out));
    assert(!out.state && out.count == 84 && out.data[83] == 42);
    assert(port.tx.at(9) == 84 && port.tx.at(13) == 4);
    port.Ack(0x32);
    port.rx.insert(port.rx.end(), {1, 2, 0xff, 0xd9});
    port.Ack(0x32);
    camera.Step(380);
    assert(camera.Read(request, 380, out) && out.count == 84);
    request.offset = 84;
    assert(camera.Read(request, 390, out));
    assert(out.state == 1 && out.count == 4 && out.data[3] == 0xd9);
    assert(camera.Read(request, 400, out) && out.state == 1);
  }
  for (uint32_t id = 2; id <= 3; ++id) {
    bajols::bcp::PhotoRequest request{id, 0, 1};
    assert(!camera.Read(request, 500, out));
    camera.Step(560);
    if (id == 2) port.rx.push_back(0xff);
    camera.Step(id == 2 ? 570 : 1160);
    assert(camera.Read(request, 1200, out) && out.state == 2 && !out.count);
  }
}
