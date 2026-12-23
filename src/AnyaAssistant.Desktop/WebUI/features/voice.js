// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const A = window.Anya;
    const { $, api, notify, session, navigate, markdownText } = A;
    const mic = $('#mic'), sphere = $('#sphere');
    const show = text => $('#notice').textContent = text;
    let audioContext, speech, looping = false, nextListen;

    function icon(button, stop, label) {
        button.classList.toggle('stop', stop);
        button.title = label;
        button.setAttribute('aria-label', label);
    }

    function mode(value, title, subtitle = '') {
        document.body.dataset.mode = value;
        $('#phase').textContent = title;
        show(subtitle);
        const label = value === 'idle' ? 'Начать запись' : value === 'listen' ? 'Завершить фразу' : 'Остановить';
        icon(mic, value !== 'idle', label);
        sphere.setAttribute('aria-label', label);
    }

    function idle(message = '') {
        if (message) loop(false);
        mode('idle', 'Говорить', message);
        if (message && $('#voice').hidden) notify(message);
    }

    function loop(value) {
        clearTimeout(nextListen);
        looping = value;
        $('#loop').setAttribute('aria-pressed', String(value));
        $('#loop').textContent = value ? 'Остановить диалог' : 'Диалог без рук';
    }

    function enableAudio() {
        audioContext ??= new AudioContext();
        if (audioContext.state === 'suspended') audioContext.resume().catch(() => {});
        return audioContext;
    }

    function stopSpeech() {
        if (!speech) return;
        speech.cancel.abort();
        speech.source?.stop();
        if (speech.button) {
            icon(speech.button, false, speech.label);
            if (speech.preview) speech.button.textContent = speech.label;
        }
        speech = null;
        idle();
    }

    function leave() {
        loop(false);
        stopSpeech();
        session.capture?.(true);
    }

    function cancel() {
        leave();
        session.request?.abort();
    }

    function readyToListen() {
        idle();
        if (!looping) return;
        show('Микрофон включится после ответа');
        nextListen = setTimeout(() => {
            if (looping && !document.hidden && !$('#voice').hidden && !$('#dialog').open && document.body.dataset.mode === 'idle')
                listen();
            else loop(false);
        }, 650);
    }

    async function readAloud(value, button, preview) {
        if (session.capture || session.request) return notify('Дождитесь завершения запроса.');
        const playing = button && speech?.button === button;
        stopSpeech();
        if (playing) return;
        const label = button?.title || button?.textContent || 'Озвучить';
        if (button) {
            loop(false);
            if (preview) button.textContent = 'Остановить';
            icon(button, true, 'Остановить озвучивание');
        }
        const current = speech = { button, label, preview, cancel:new AbortController() };
        mode('talk','Говорю');
        try {
            const ctx = enableAudio();
            let playback = Promise.resolve();
            const chunks = preview ? [value] : markdownText(value).match(/.{1,190}(?=\s|$)|.{1,190}/gsu) || [];
            for (const part of chunks) {
                if (speech !== current) return;
                const text = part.trim();
                if (!text) continue;
                const clip = preview
                    ? await api('voicePreview', {settings:preview}, current.cancel.signal)
                    : await api('speak', {text}, current.cancel.signal);
                await playback;
                if (speech !== current) return;
                if (ctx.state !== 'running') throw Error('Разрешите воспроизведение звука в окне приложения.');
                const pcm = new Int16Array(Uint8Array.from(atob(clip.audio), c => c.charCodeAt(0)).buffer);
                if (!pcm.length) continue;
                const buffer = ctx.createBuffer(1, pcm.length, clip.rate);
                buffer.getChannelData(0).set(Float32Array.from(pcm, x => x/32768));
                const source = current.source = ctx.createBufferSource();
                source.buffer = buffer;
                source.connect(ctx.destination);
                playback = new Promise(done => { source.onended = () => { source.disconnect(); done(); }; });
                source.start();
            }
            await playback;
            if (speech !== current) return;
            stopSpeech();
            if (!button) readyToListen();
        } catch (error) {
            if (speech !== current) return;
            stopSpeech();
            idle(error.message || 'Проверьте голос и устройство вывода.');
        }
    }

    async function listen() {
        if (speech || session.request) return cancel();
        if (session.capture) return session.capture(false);
        if (!session.state?.voice) return idle('Модель распознавания не найдена. Проверьте настройки голоса.');
        try { enableAudio(); } catch { /* Запись доступна без аудиовыхода. */ }
        clearTimeout(nextListen);
        const key = A.shortcuts.label('cancel');
        mode('listen','Слушаю','После паузы отправлю фразу' + (key ? ' · ' + key + ' — отмена' : ''));
        const capture = new AbortController();
        const id = A.nextId();
        session.capture = cancel => cancel ? capture.abort() : A.post('stop', id);
        let words, draft;
        try {
            const result = await api('voice', {}, capture.signal, (kind, value) => {
                if (capture.signal.aborted) return;
                if (kind === 'level') A.pulse(value);
                if (kind === 'partial') {
                    draft ??= A.messages.transcript('',true);
                    draft.textContent = value;
                    $('#transcript').scrollTop = $('#transcript').scrollHeight;
                    show($('#transcript').hidden ? value.slice(-60) : '');
                }
                if (kind === 'recognizing') mode('thinking','Распознаю речь…');
            }, id);
            words = result.text;
        } catch (error) {
            return idle(capture.signal.aborted ? 'Запись отменена' : error.message);
        } finally {
            draft?.previousElementSibling?.remove();
            draft?.remove();
            session.capture = null;
            A.pulse(0);
        }
        if (capture.signal.aborted) return idle('Запись отменена');
        if (!words?.trim()) return idle('Не расслышала. Попробуйте ещё раз.');
        await A.chat.ask(words, true);
    }

    function activate() {
        if ($('#dialog').open) return;
        navigate('voice');
        if (!speech && !session.request && !session.capture && !looping)
            loop(!!session.state?.preferences.behavior.handsFree);
        return listen();
    }

    function captions(visible) {
        $('#transcript').hidden = !visible;
        $('#captions').setAttribute('aria-pressed', String(visible));
    }

    function render(state) {
        $('#micName').textContent = 'Микрофон · ' + (state.microphone || 'Системный');
        captions(state.preferences.behavior.captions);
        if (!state.voice) show('Выберите модель распознавания в настройках голоса.');
    }

    sphere.onclick = mic.onclick = $('#dictate').onclick = activate;
    $('#loop').onclick = () => {
        if (looping) return cancel();
        loop(true);
        if (!session.capture && !session.request && !speech) listen();
    };
    $('#keyboard').onclick = () => { navigate('chat'); $('#compose textarea').focus(); };
    $('#end').onclick = () => { cancel(); navigate('chat'); };
    $('#captions').onclick = () => A.settings.behavior({ captions:$('#transcript').hidden });
    $('#voiceOptions').onclick = () => A.settings.open('voicePanel');
    document.addEventListener('visibilitychange', () => { if (document.hidden) leave(); });
    idle();
    A.voice = { activate, cancel, leave, mode, idle, icon, readAloud, readyToListen, render };
})();
