// Transport adapters expose send(Uint8Array) and subscribe(callback) -> unsubscribe.
export class MidiRouter {
  constructor({ hardware, editor, observe = () => {}, onError = console.error }) {
    this.hardware = hardware;
    this.editor = editor;
    this.observe = observe;
    this.onError = onError;
    this.unsub = [];
  }
  start() {
    if (this.unsub.length) return;
    const forward = (source, destination, direction) => source.subscribe(bytes => {
      const packet = Uint8Array.from(bytes);
      try { destination.send(packet.slice()); } catch (error) { this.onError(error); return; }
      try { this.observe(direction, packet); } catch (error) { this.onError(error); }
    });
    try {
      this.unsub.push(forward(this.hardware, this.editor, "hardware"));
      this.unsub.push(forward(this.editor, this.hardware, "editor"));
    } catch (error) { this.stop(); throw error; }
  }
  stop() { for (const unsubscribe of this.unsub.splice(0)) unsubscribe(); }
}
