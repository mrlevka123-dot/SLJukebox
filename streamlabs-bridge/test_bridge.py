import asyncio
import hashlib
import hmac
import importlib.util
import pathlib
import struct
import sys
import unittest

SPEC = importlib.util.spec_from_file_location("bridge", pathlib.Path(__file__).with_name("bridge.py"))
bridge = importlib.util.module_from_spec(SPEC)
sys.modules[SPEC.name] = bridge
SPEC.loader.exec_module(bridge)


class PacketTests(unittest.TestCase):
    def setUp(self):
        self.key = bytes(range(32))
        self.relay = bridge.AudioRelay(self.key)
        self.received = []

    def packet(self, stream=0, sequence=1, session=123, samples=(0.25, -0.25)):
        frames = len(samples) // 2
        prefix = struct.pack("<8sIIIIQIQ", b"GDSFX3\0\0", 3, sequence, 48000, frames, 1000000, stream, session)
        pcm = struct.pack("<" + "f" * len(samples), *samples)
        body = prefix + bytes(16) + pcm
        tag = hmac.new(self.key, body[:44] + body[60:], hashlib.sha256).digest()[:16]
        return prefix + tag + pcm

    def test_accepts_authenticated_music_and_effects(self):
        self.relay.datagram_received(self.packet(stream=0), ("127.0.0.1", 50000))
        self.relay.datagram_received(self.packet(stream=1), ("127.0.0.1", 50000))
        self.assertEqual(self.relay.accepted, 2)
        self.assertEqual(self.relay.rejected, 0)

    def test_relay_header_preserves_stream_id(self):
        client = object()
        queue = asyncio.Queue()
        self.relay.clients[client] = queue
        self.relay.datagram_received(self.packet(stream=1), ("127.0.0.1", 50000))
        payload = queue.get_nowait()
        magic, rate, frames, stream = bridge.OUTPUT_HEADER.unpack_from(payload)
        self.assertEqual(magic, bridge.OUTPUT_MAGIC)
        self.assertEqual(rate, 48000)
        self.assertEqual(frames, 1)
        self.assertEqual(stream, 1)
        self.assertEqual(len(payload), 20 + 8)

    def test_rejects_bad_tag(self):
        packet = bytearray(self.packet())
        packet[44] ^= 0x80
        self.relay.datagram_received(bytes(packet), ("127.0.0.1", 50000))
        self.assertEqual(self.relay.accepted, 0)
        self.assertEqual(self.relay.rejected, 1)

    def test_rejects_non_loopback_sender(self):
        self.relay.datagram_received(self.packet(), ("192.0.2.1", 50000))
        self.assertEqual(self.relay.accepted, 0)

    def test_rejects_duplicate_sequence(self):
        packet = self.packet(sequence=7)
        self.relay.datagram_received(packet, ("127.0.0.1", 50000))
        self.relay.datagram_received(packet, ("127.0.0.1", 50000))
        self.assertEqual(self.relay.accepted, 1)
        self.assertEqual(self.relay.rejected, 1)


if __name__ == "__main__":
    unittest.main()
