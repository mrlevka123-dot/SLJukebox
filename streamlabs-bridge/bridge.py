#!/usr/bin/env python3
"""Loopback-only UDP-to-WebSocket bridge for the Geometry Dash capture mod."""
from __future__ import annotations

import asyncio
import hashlib
import hmac
import json
import os
import pathlib
import socket
import struct
import sys
import time
from dataclasses import dataclass

import websockets

UDP_HOST = "127.0.0.1"
UDP_PORT = 39022
WS_HOST = "127.0.0.1"
WS_PORT = 39023
PACKET_HEADER = 60
MAX_FRAMES = 512
MAGIC = b"GDSFX3\0\0"
OUTPUT_MAGIC = b"GDAUD1\0\0"
OUTPUT_HEADER = struct.Struct("<8sIII")
PACKET_PREFIX = struct.Struct("<8sIIIIQIQ")
TAG_OFFSET = 44
SAMPLES_OFFSET = 60
ALLOWED_RATE_MIN = 8000
ALLOWED_RATE_MAX = 192000


def key_path() -> pathlib.Path:
    root = os.environ.get("LOCALAPPDATA")
    if not root:
        raise RuntimeError("LOCALAPPDATA is not set; run this on Windows.")
    return pathlib.Path(root) / "OBS Jukebox" / "link-key"


def load_key(path: pathlib.Path) -> bytes:
    try:
        text = path.read_text(encoding="ascii").strip()
    except OSError as exc:
        raise RuntimeError(f"Can't read the Geometry Dash link key at {path}: {exc}") from exc
    if len(text) != 64:
        raise RuntimeError("The Geometry Dash link key must contain exactly 64 hex digits.")
    try:
        return bytes.fromhex(text)
    except ValueError as exc:
        raise RuntimeError("The Geometry Dash link key is not valid hexadecimal.") from exc


@dataclass
class StreamState:
    sequence: int | None = None
    timestamp: int | None = None


class AudioRelay(asyncio.DatagramProtocol):
    def __init__(self, key: bytes):
        self.key = key
        self.transport: asyncio.DatagramTransport | None = None
        self.clients: dict = {}
        self.states = {0: StreamState(), 1: StreamState()}
        self.session_id: int | None = None
        self.accepted = 0
        self.rejected = 0
        self.last_status = 0.0

    def connection_made(self, transport):
        self.transport = transport
        print(f"Listening for Geometry Dash audio on udp://{UDP_HOST}:{UDP_PORT}")

    def datagram_received(self, data: bytes, addr):
        if addr[0] != "127.0.0.1" or len(data) < SAMPLES_OFFSET:
            self.rejected += 1
            return
        if data[:8] != MAGIC:
            self.rejected += 1
            return
        try:
            magic, version, sequence, rate, frames, timestamp, stream, session = PACKET_PREFIX.unpack_from(data)
        except struct.error:
            self.rejected += 1
            return
        if version != 3 or stream not in (0, 1) or not (1 <= frames <= MAX_FRAMES):
            self.rejected += 1
            return
        if not (ALLOWED_RATE_MIN <= rate <= ALLOWED_RATE_MAX):
            self.rejected += 1
            return
        expected_size = SAMPLES_OFFSET + frames * 2 * 4
        if len(data) != expected_size:
            self.rejected += 1
            return
        supplied_tag = data[TAG_OFFSET:SAMPLES_OFFSET]
        digest = hmac.new(self.key, data[:TAG_OFFSET] + data[SAMPLES_OFFSET:], hashlib.sha256).digest()[:16]
        if not hmac.compare_digest(supplied_tag, digest):
            self.rejected += 1
            return
        if not session:
            self.rejected += 1
            return

        if self.session_id != session:
            self.session_id = session
            self.states = {0: StreamState(), 1: StreamState()}
            self._broadcast_status("Geometry Dash capture connected")

        state = self.states[stream]
        if state.sequence is not None:
            # Sequence is uint32 and wraps naturally.
            delta = (sequence - state.sequence) & 0xFFFFFFFF
            if delta == 0 or delta > 0x7FFFFFFF:
                self.rejected += 1
                return
        if state.timestamp is not None and timestamp + 2_000_000 < state.timestamp:
            self.rejected += 1
            return
        state.sequence = sequence
        state.timestamp = timestamp

        # The Geode mod emits little-endian float32 stereo samples on Windows.
        # Convert NaN/Inf to silence without changing the PCM block length.
        samples = bytearray(data[SAMPLES_OFFSET:])
        for offset in range(0, len(samples), 4):
            value = struct.unpack_from("<f", samples, offset)[0]
            if not (value == value and abs(value) != float("inf")):
                struct.pack_into("<f", samples, offset, 0.0)
        packet = OUTPUT_HEADER.pack(OUTPUT_MAGIC, rate, frames, stream) + samples
        self.accepted += 1
        for client, queue in tuple(self.clients.items()):
            if queue.full():
                try:
                    queue.get_nowait()
                    queue.task_done()
                except asyncio.QueueEmpty:
                    pass
            try:
                queue.put_nowait(packet)
            except asyncio.QueueFull:
                pass
        now = time.monotonic()
        if now - self.last_status >= 5:
            self.last_status = now
            print(f"Relaying audio: {self.accepted} blocks accepted, {self.rejected} rejected, {len(self.clients)} browser source(s)")

    async def _writer(self, client, queue):
        try:
            while True:
                payload = await queue.get()
                try:
                    await client.send(payload)
                finally:
                    queue.task_done()
        except Exception:
            pass
        finally:
            self.clients.pop(client, None)

    def _broadcast_status(self, message: str):
        payload = json.dumps({"type": "status", "message": message})
        for client, queue in tuple(self.clients.items()):
            if queue.full():
                try:
                    queue.get_nowait()
                    queue.task_done()
                except asyncio.QueueEmpty:
                    pass
            try:
                queue.put_nowait(payload)
            except asyncio.QueueFull:
                pass


async def main():
    keyfile = key_path()
    key = load_key(keyfile)
    relay = AudioRelay(key)

    async def browser_connected(websocket):
        # websockets binds only to loopback; reject any non-local peer defensively.
        peer = websocket.remote_address
        request = getattr(websocket, "request", None)
        if request is not None and request.path != "/audio":
            await websocket.close(code=1008, reason="Use the /audio endpoint")
            return
        if not peer or peer[0] not in ("127.0.0.1", "::1"):
            await websocket.close(code=1008, reason="Loopback clients only")
            return
        queue = asyncio.Queue(maxsize=128)
        relay.clients[websocket] = queue
        writer = asyncio.create_task(relay._writer(websocket, queue))
        print("Streamlabs browser source connected")
        try:
            await websocket.send(json.dumps({"type": "status", "message": "Bridge ready; waiting for Geometry Dash audio"}))
            async for _ in websocket:
                # The browser source is receive-only.
                pass
        finally:
            relay.clients.pop(websocket, None)
            writer.cancel()
            await asyncio.gather(writer, return_exceptions=True)
            print("Streamlabs browser source disconnected")

    loop = asyncio.get_running_loop()
    transport, _ = await loop.create_datagram_endpoint(
        lambda: relay, local_addr=(UDP_HOST, UDP_PORT), family=socket.AF_INET
    )
    try:
        async with websockets.serve(
            browser_connected, WS_HOST, WS_PORT, max_size=1024, ping_interval=20,
            ping_timeout=20, origins=None
        ):
            print(f"WebSocket ready at ws://{WS_HOST}:{WS_PORT}/audio")
            print(f"Using link key: {keyfile}")
            print("Press Ctrl+C to stop.")
            await asyncio.Future()
    finally:
        transport.close()


if __name__ == "__main__":
    try:
        asyncio.run(main())
    except KeyboardInterrupt:
        print("\nBridge stopped.")
    except Exception as error:
        print(f"Bridge error: {error}", file=sys.stderr)
        raise SystemExit(1)
