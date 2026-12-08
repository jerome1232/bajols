#include <BajolsProtocol.h>
#include <string.h>

namespace {
using namespace bajols::bcp;

// Set this to the vehicle ID from the sub Mega's provisioning manifest.
constexpr char kVehicleId[] = "2C0AEAB3A4894D3EDCB597DB81374FA9";
constexpr uint16_t kStatusTimeoutMs = 500;
constexpr uint16_t kPhaseTimeoutMs = 3000;

enum class Phase { Idle, Handshake, Clearing, Qualifying, Arming, Running, Stopped };

Phase phase = Phase::Idle;
StreamDecoder decoder(Direction::kVehicleToPc);
OpaqueId128 expected_id = {};
OpaqueId128 nonce = {};
SessionId session = {};
uint32_t incoming = 0;
uint32_t outgoing = 0;
uint32_t phase_at = 0;
uint32_t sent_at = 0;
uint32_t heartbeat_at = 0;
uint32_t status_at = 0;
uint32_t ticket_at = 0;
uint32_t leg_at = 0;
uint16_t leg_duration = 0;
bool ready = false;
bool compatible = false;
bool have_status = false;
bool clear_only = false;
bool clear_requested = false;
VehicleStatus status = {};
ControlTicket ticket = {};
int16_t forward = 0;
int16_t yaw = 0;
int16_t dive = 0;

bool LoadVehicleId() {
  if (strlen(kVehicleId) != 32) {
    return false;
  }
  bool nonzero = false;
  for (uint8_t i = 0; i < 32; ++i) {
    const char digit = kVehicleId[i];
    const char lower = digit | 0x20;
    uint8_t value;
    if (digit >= '0' && digit <= '9') {
      value = digit - '0';
    } else if (lower >= 'a' && lower <= 'f') {
      value = lower - 'a' + 10;
    } else {
      return false;
    }
    expected_id.bytes[i / 2] = (expected_id.bytes[i / 2] << 4) | value;
    nonzero |= value != 0;
  }
  return nonzero;
}

bool Send(Packet& packet, MessageType type) {
  if (outgoing >= 0xFFFFFFFDUL) {
    return false;
  }
  packet.header = {type, session, type == MessageType::kHello ? 0 : ++outgoing};
  uint8_t wire[kMaxWireSize];
  size_t length;
  Error error;
  return Encode(packet, Direction::kPcToVehicle, wire, sizeof wire, length, error)
      && Serial1.write(wire, length) == length;
}

void Stop(const __FlashStringHelper* reason) {
  const bool arm_requested = phase == Phase::Arming || phase == Phase::Running;
  phase = Phase::Stopped;
  if (arm_requested) {
    Packet packet = {};
    packet.message.disarm = {2};
    Send(packet, MessageType::kDisarm);
  }
  Serial.println(reason);
  Serial.println(F("Movement stopped. Reset this Mega before another run."));
}

void Receive(const Packet& packet, uint32_t now) {
  if (phase == Phase::Idle || phase == Phase::Stopped) {
    return;
  }
  if (packet.header.type == MessageType::kHelloReply && session.boot_counter == 0) {
    const HelloReply& reply = packet.message.hello_reply;
    if (reply.selected_version != kVersion || packet.header.sequence == 0 ||
        packet.header.session.boot_counter == 0 || packet.header.session.session_counter == 0 ||
        memcmp(reply.nonce.bytes, nonce.bytes, sizeof nonce.bytes) != 0) {
      return;
    }
    if (memcmp(reply.vehicle_id.bytes, expected_id.bytes, sizeof expected_id.bytes) != 0) {
      Stop(F("Unexpected vehicle ID."));
      return;
    }
    session = packet.header.session;
    incoming = packet.header.sequence;
    sent_at = now - 250;
    Serial.println(F("Serial1 RX: HelloReply, vehicle ID verified."));
    return;
  }

  if (session.boot_counter == 0 ||
      packet.header.session.boot_counter != session.boot_counter ||
      packet.header.session.session_counter != session.session_counter ||
      packet.header.sequence <= incoming) {
    return;
  }
  incoming = packet.header.sequence;
  switch (packet.header.type) {
    case MessageType::kSessionReady:
      if (!ready) {
        Serial.println(F("Serial1 RX: SessionReady."));
      }
      ready = true;
      break;
    case MessageType::kCapabilities: {
      const Capabilities& caps = packet.message.capabilities;
      compatible = (caps.supported_modes & 1) && (caps.supported_axes & 7) == 7 &&
          caps.movement_interval_ms == kMovementIntervalMs &&
          caps.command_timeout_ms == kCommandTimeoutMs &&
          caps.ticket_interval_ms == kTicketIntervalMs &&
          caps.ticket_lifetime_ms == kTicketLifetimeMs &&
          caps.neutral_hold_ms == kNeutralHoldMs &&
          caps.neutral_tolerance == kNeutralTolerance;
      if (!compatible) {
        Stop(F("Vehicle lacks the expected bench movement capabilities."));
      } else if (phase == Phase::Handshake) {
        Serial.println(F("Serial1 RX: movement capabilities verified."));
      }
      break;
    }
    case MessageType::kVehicleStatus:
      status = packet.message.status;
      status_at = now;
      if (!have_status) {
        have_status = true;
        Serial.print(F("Serial1 RX: VehicleStatus. Safety state "));
        Serial.print(static_cast<uint8_t>(status.safety_state));
        Serial.print(F(", owner "));
        Serial.print(static_cast<uint8_t>(status.movement_owner));
        Serial.print(F(", arming blockers 0x"));
        Serial.println(status.arming_blockers, HEX);
      }
      break;
    case MessageType::kControlTicket:
      ticket = packet.message.control_ticket;
      ticket_at = now;
      break;
    case MessageType::kCommandResult: {
      const CommandResult& result = packet.message.command_result;
      if (phase == Phase::Clearing && result.request_id == 1 &&
          result.original_message_type == MessageType::kClearFailsafe &&
          result.result != CommandResultCode::kAccepted) {
        Serial.print(F("Clear request rejected, BCP result "));
        Serial.println(static_cast<uint8_t>(result.result));
        Stop(F("Check the D29 stop loop and D28 PC ownership."));
      }
      if (phase == Phase::Arming && result.request_id == 1 &&
          result.original_message_type == MessageType::kArm &&
          result.result != CommandResultCode::kAccepted) {
        Serial.print(F("Arm rejected, BCP result "));
        Serial.println(static_cast<uint8_t>(result.result));
        Stop(F("Check vehicle arming conditions."));
      }
      break;
    }
    default:
      break;
  }
}

// Print the signed BCP effort as a direction and a percentage of full effort.
void PrintEffort(int16_t effort, const __FlashStringHelper* positive,
                 const __FlashStringHelper* negative) {
  if (effort == 0) {
    Serial.print(F("neutral"));
    return;
  }
  Serial.print(effort > 0 ? positive : negative);
  Serial.print(' ');
  Serial.print(abs(effort) / 10.0, 1);
  Serial.print('%');
}

void ChooseLeg(uint32_t now) {
  leg_at = now;
  leg_duration = random(1500, 4001);
  forward = random(250, kFullEffort + 1);
  yaw = random(-300, 301);
  dive = random(-250, 251);
  Serial.print(F("Selected for "));
  Serial.print(leg_duration / 1000.0, 2);
  Serial.print(F(" s | Thrust "));
  PrintEffort(forward, F("ahead"), F("reverse"));
  Serial.print(F(" | Yaw "));
  PrintEffort(yaw, F("starboard"), F("port"));
  Serial.print(F(" | Pitch "));
  PrintEffort(dive, F("dive"), F("rise"));
  Serial.println();
}

void Tick(uint32_t now) {
  Packet packet = {};
  if (phase == Phase::Handshake) {
    if (ready && compatible && have_status) {
      phase = clear_only ? Phase::Clearing : Phase::Qualifying;
      phase_at = now;
      sent_at = now - kMovementIntervalMs;
      heartbeat_at = now;
      Serial.println(clear_only ? F("Session ready. Checking emergency latch.")
                                : F("Session ready. Qualifying neutral input."));
    } else if (now - phase_at >= kPhaseTimeoutMs) {
      Stop(F("BCP handshake timed out."));
    } else if (now - sent_at >= 250) {
      sent_at = now;
      if (session.boot_counter == 0) {
        packet.message.hello = {nonce, kVersion};
        Serial.println(F("Serial1 TX: Hello."));
        if (!Send(packet, MessageType::kHello)) {
          Stop(F("Hello send failed."));
        }
      } else {
        packet.message.session_confirm = {nonce};
        Serial.println(F("Serial1 TX: SessionConfirm."));
        if (!Send(packet, MessageType::kSessionConfirm)) {
          Stop(F("SessionConfirm send failed."));
        }
      }
    }
    return;
  }

  if (phase == Phase::Idle || phase == Phase::Stopped) {
    return;
  }
  if (phase == Phase::Clearing) {
    if (now - phase_at >= kPhaseTimeoutMs || now - status_at >= kStatusTimeoutMs ||
        status.movement_owner != MovementOwner::kPc || HasUnknownControlValues(status)) {
      Stop(F("Latch clear did not complete. Check stop loop and ownership."));
    } else if (status.safety_state == SafetyState::kDisarmed) {
      Stop(clear_requested ? F("Emergency latch cleared. Sub Mega disarmed.")
                           : F("Sub Mega is already disarmed."));
    } else if (status.safety_state != SafetyState::kEmergencyStopLatched) {
      Stop(F("Sub Mega is not in the emergency-latched state."));
    } else if (!clear_requested && status.buoyancy_action == BuoyancyAction::kEmergencyEvacuation &&
               (status.buoyancy_action_status == ActionStatus::kCompleted ||
                status.buoyancy_action_status == ActionStatus::kFailed ||
                status.buoyancy_action_status == ActionStatus::kUnavailable) &&
               ticket.ticket_id != 0 && ticket.validity_ms == kTicketLifetimeMs &&
               now - ticket_at < 250 && ticket.control_generation == status.control_generation) {
      packet.message.clear_failsafe = {1, ticket.ticket_id, ticket.control_generation};
      clear_requested = Send(packet, MessageType::kClearFailsafe);
      if (clear_requested) {
        Serial.println(F("Serial1 TX: Clear emergency latch."));
      } else {
        Stop(F("Clear request send failed."));
      }
    }
    return;
  }
  if (status.safety_state == SafetyState::kEmergencyStopLatched) {
    Stop(F("Emergency latch set. Close D29 to GND, then reset this Mega and send c."));
    return;
  }
  const bool armed = status.safety_state == SafetyState::kArmed;
  if (now - status_at >= kStatusTimeoutMs || HasUnknownControlValues(status) ||
      status.movement_owner != MovementOwner::kPc || status.active_restrictions != 0 ||
      (!armed && status.safety_state != SafetyState::kDisarmed) ||
      (phase == Phase::Running && !armed) || (phase == Phase::Qualifying && armed)) {
    Stop(F("Vehicle status or ownership no longer permits this bench run."));
    return;
  }
  if (phase != Phase::Running && now - phase_at >= kPhaseTimeoutMs) {
    Serial.print(F("Arming blockers: 0x"));
    Serial.println(status.arming_blockers, HEX);
    Stop(F("Timed out waiting to arm."));
    return;
  }
  if (now - heartbeat_at >= kHeartbeatIntervalMs) {
    heartbeat_at = now;
    if (!Send(packet, MessageType::kHeartbeat)) {
      Stop(F("Heartbeat send failed."));
      return;
    }
  }
  if (ticket.validity_ms != kTicketLifetimeMs || ticket.ticket_id == 0 ||
      now - ticket_at >= 250 || ticket.control_generation != status.control_generation) {
    if (phase == Phase::Running && now - ticket_at >= 250) {
      Stop(F("Control tickets expired."));
    }
    return;
  }

  if (phase == Phase::Arming && armed) {
    phase = Phase::Running;
    ChooseLeg(now);
  }
  if (now - sent_at < kMovementIntervalMs) {
    return;
  }
  sent_at = now;
  if (phase == Phase::Qualifying && status.arming_blockers == 0 &&
      status.neutral_hold_progress_ms >= kNeutralHoldMs) {
    Serial.println(F("Serial1 TX: Arm."));
    packet.message.arm = {1, ticket.ticket_id, ticket.control_generation};
    if (Send(packet, MessageType::kArm)) {
      phase = Phase::Arming;
      phase_at = now;
    } else {
      Stop(F("Arm send failed."));
    }
    return;
  }

  if (phase == Phase::Running && now - leg_at >= leg_duration) {
    ChooseLeg(now);
  }
  packet.message.movement = {ticket.ticket_id, ticket.control_generation,
      forward, yaw, dive};
  if (!Send(packet, MessageType::kMovementCommand)) {
    Stop(F("Movement send failed."));
  }
}
}  // namespace

void setup() {
  Serial.begin(kSerialBaudRate);
  Serial1.begin(kSerialBaudRate);
  Serial.println(F("Bench control Mega ready. Serial1 BCP at 115200 baud."));
  if (LoadVehicleId()) {
    Serial.println(F("Send g to start, x to stop, or c to clear the emergency latch."));
  } else {
    phase = Phase::Stopped;
    Serial.println(F("Set kVehicleId to the provisioned sub Mega ID and upload again."));
  }
}

void loop() {
  if (Serial.available()) {
    const int command = Serial.read();
    if (command == 'x' && phase != Phase::Idle && phase != Phase::Stopped) {
      Stop(F("Operator stop."));
    } else if ((command == 'g' || command == 'c') && phase == Phase::Idle) {
      clear_only = command == 'c';
      Serial.println(clear_only ? F("Clear received. Connecting to the sub Mega.")
                                : F("Start received. Connecting to the sub Mega."));
      randomSeed(micros() ^ (static_cast<unsigned long>(analogRead(A15)) << 16));
      for (uint8_t& byte : nonce.bytes) {
        byte = random(256);
      }
      phase = Phase::Handshake;
      phase_at = millis();
      sent_at = phase_at - 250;
    } else if (command == 'g') {
      Serial.println(F("Start unavailable. Reset the bench control Mega for a new run."));
    }
  }
  for (uint8_t count = 0; count < 64 && Serial1.available(); ++count) {
    Packet packet;
    Error error;
    if (decoder.Push(Serial1.read(), packet, error) == StreamResult::kPacketReady) {
      Receive(packet, millis());
    }
  }
  Tick(millis());
}
