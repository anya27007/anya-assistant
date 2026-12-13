class PCM extends AudioWorkletProcessor {
    process(inputs) {
        const data = inputs[0]?.[0];
        if (data) this.port.postMessage(Int16Array.from(data, v => Math.max(-1, Math.min(1,v))*32767));
        return true;
    }
}
registerProcessor('pcm',PCM);
