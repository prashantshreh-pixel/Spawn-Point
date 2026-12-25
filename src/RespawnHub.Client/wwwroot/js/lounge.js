// Respawn Console Game Hub — Web Audio API Chime Synthesizer & Print Helpers
// Zero external audio asset dependencies.

(function () {
    let audioCtx = null;

    function getAudioContext() {
        const AudioContextClass = window.AudioContext || window.webkitAudioContext;
        if (!AudioContextClass) {
            return null;
        }
        if (!audioCtx) {
            audioCtx = new AudioContextClass();
        }
        if (audioCtx.state === 'suspended') {
            audioCtx.resume().catch(() => { });
        }
        return audioCtx;
    }

    function scheduleTone(ctx, freq, startOffset, duration, type, peakGain) {
        const now = ctx.currentTime + startOffset;
        const osc = ctx.createOscillator();
        const gain = ctx.createGain();

        osc.type = type || 'sine';
        osc.frequency.setValueAtTime(freq, now);

        gain.gain.setValueAtTime(0.0001, now);
        gain.gain.exponentialRampToValueAtTime(peakGain, now + 0.015);
        gain.gain.exponentialRampToValueAtTime(0.0001, now + duration);

        osc.connect(gain);
        gain.connect(ctx.destination);

        osc.start(now);
        osc.stop(now + duration + 0.02);
    }

    function playChime(kind) {
        try {
            const ctx = getAudioContext();
            if (!ctx) {
                return false;
            }

            const mode = (kind || 'order').toLowerCase();

            if (mode === 'warning' || mode === 'fiveminutewarning') {
                // Urgent dual-pulse warning chime (A5 -> F5 -> A5)
                scheduleTone(ctx, 880.0, 0.00, 0.18, 'triangle', 0.22);
                scheduleTone(ctx, 698.46, 0.20, 0.18, 'triangle', 0.20);
                scheduleTone(ctx, 880.0, 0.42, 0.28, 'triangle', 0.24);
            } else if (mode === 'extension') {
                // Crisp ascending notification chime for extension requests (D6 -> A6)
                scheduleTone(ctx, 1174.66, 0.00, 0.14, 'sine', 0.18);
                scheduleTone(ctx, 1760.0, 0.14, 0.28, 'sine', 0.20);
            } else if (mode === 'success') {
                // Soft confirmation chime
                scheduleTone(ctx, 783.99, 0.00, 0.12, 'sine', 0.14);
                scheduleTone(ctx, 1046.5, 0.11, 0.20, 'sine', 0.16);
            } else {
                // Default "order": bright pantry triad chime (C6 -> E6 -> G6)
                scheduleTone(ctx, 1046.5, 0.00, 0.15, 'triangle', 0.20);
                scheduleTone(ctx, 1318.51, 0.13, 0.16, 'triangle', 0.22);
                scheduleTone(ctx, 1567.98, 0.26, 0.30, 'sine', 0.24);
            }

            return true;
        } catch (err) {
            console.warn('Respawn audio chime skipped:', err);
            return false;
        }
    }

    function unlockAudio() {
        try {
            const ctx = getAudioContext();
            if (ctx && ctx.state === 'suspended') {
                ctx.resume().catch(() => { });
            }
            return true;
        } catch {
            return false;
        }
    }

    function triggerPrint() {
        try {
            window.print();
            return true;
        } catch (err) {
            console.warn('Print trigger failed:', err);
            return false;
        }
    }

    async function copyToClipboard(text) {
        try {
            if (navigator.clipboard && navigator.clipboard.writeText) {
                await navigator.clipboard.writeText(text);
                return true;
            }
        } catch {
            // Fallback below
        }
        try {
            const el = document.createElement('textarea');
            el.value = text;
            el.setAttribute('readonly', '');
            el.style.position = 'absolute';
            el.style.left = '-9999px';
            document.body.appendChild(el);
            el.select();
            document.execCommand('copy');
            document.body.removeChild(el);
            return true;
        } catch {
            return false;
        }
    }

    window.playChime = playChime;
    window.triggerPrint = triggerPrint;
    window.respawnLounge = {
        playChime,
        unlockAudio,
        triggerPrint,
        copyToClipboard
    };
})();
