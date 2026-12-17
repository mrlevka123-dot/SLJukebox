class StreamlabsJukeboxPCM extends AudioWorkletProcessor {
  constructor() {
    super();
    this.blocks = [];
    this.offset = 0;
    this.queuedFrames = 0;
    this.started = false;
    this.prebufferFrames = 480 * 5;
    this.maxQueuedFrames = 480 * 40;

    this.port.onmessage = event => {
      const buffer = event.data;
      if (!(buffer instanceof ArrayBuffer) || buffer.byteLength !== 480 * 2 * 4) return;
      const samples = new Float32Array(buffer);
      this.blocks.push(samples);
      this.queuedFrames += 480;

      // If the browser stalls for a while, discard old audio rather than building latency forever.
      while (this.queuedFrames > this.maxQueuedFrames && this.blocks.length > 1) {
        const removed = this.blocks.shift();
        const removedFrames = removed.length / 2 - this.offset;
        this.queuedFrames -= removedFrames;
        this.offset = 0;
      }
    };
  }

  process(_inputs, outputs) {
    const output = outputs[0];
    if (!output || output.length < 2) return true;
    const left = output[0];
    const right = output[1];
    left.fill(0);
    right.fill(0);

    if (!this.started) {
      if (this.queuedFrames < this.prebufferFrames) return true;
      this.started = true;
    }

    let written = 0;
    while (written < left.length && this.blocks.length) {
      const block = this.blocks[0];
      const available = block.length / 2 - this.offset;
      const count = Math.min(left.length - written, available);
      for (let i = 0; i < count; i++) {
        left[written + i] = block[(this.offset + i) * 2];
        right[written + i] = block[(this.offset + i) * 2 + 1];
      }
      written += count;
      this.offset += count;
      this.queuedFrames -= count;
      if (this.offset >= block.length / 2) {
        this.blocks.shift();
        this.offset = 0;
      }
    }

    // If playback runs out of buffered PCM, return to prebuffer mode before
    // resuming. This prevents the next arriving packet from playing with no
    // safety margin after a brief WebSocket/CPU stall.
    if (this.blocks.length === 0) this.started = false;
    return true;
  }
}

registerProcessor("sl-jukebox-pcm", StreamlabsJukeboxPCM);
