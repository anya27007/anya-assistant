// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const A = window.Anya;
    const { $, api, element, session, navigate, notify, refresh } = A;
    const box = $('#compose textarea'), log = $('#log');
    let offset = 0;

    function bottom() {
        log.scrollTop = log.scrollHeight;
        $('#transcript').scrollTop = $('#transcript').scrollHeight;
    }

    function renderOptions(chat) {
        const auto = session.autoOpen.has(chat);
        const unlimited = session.unlimitedIterations.has(chat);
        $('#autoOpen').setAttribute('aria-pressed', String(auto));
        $('#unlimitedIterations').setAttribute('aria-pressed', String(unlimited));
        $('#voiceOptionsStatus').textContent = [auto && 'Автооткрытие', unlimited && 'Без лимита'].filter(Boolean).join(' · ');
    }

    function render(state, reload) {
        $('#title').textContent = state.user.chat;
        renderOptions(state.user.chat);
        const mode = A.settings.modeName(state.mode);
        $('#status').textContent = [mode, state.model].filter(Boolean).join(' · ');
        $('#status').title = $('#status').textContent;
        $('#undo').hidden = !state.undoPath;
        $('#undo').title = state.undoPath || '';
        if (reload) {
            offset = state.history.length;
            $('#earlier').hidden = offset < 8 || (!state.preferences.behavior.saveHistory && state.user.chat === 'Основной');
            A.messages.turns(state.history);
            bottom();
        }
        const empty = !$('#messages').childElementCount;
        $('#welcome').hidden = !empty;
        $('#welcome p').textContent = state.mode === 'CommandOnly'
            ? 'Запустите команду или выберите модель в настройках.'
            : 'Напишите сообщение или начните голосовой диалог.';
        $('#share').disabled = empty;
        $('#suggestions').hidden = !empty;
        $('#suggestions').replaceChildren();
        const suggestions = [['Мои команды', '/commands'], ['Возможности', '/help']];
        if (state.tools.includes('web.search')) suggestions.splice(1, 0, ['Поиск в интернете', '/search query ']);
        for (const [title, text] of suggestions) {
            const button = element('button', title);
            button.onclick = () => { box.value = text; box.focus(); };
            $('#suggestions').append(button);
        }
    }

    async function ask(raw, spoken = false, silent = false) {
        const text = raw.trim();
        if (!text || session.request || session.capture || $('#dialog').open) return;
        if (text.length > 4096) return notify('Сократите запрос до 4096 символов.');
        if (!session.state) return notify('Подключение к Desktop недоступно.');
        if (!spoken) A.voice.leave();
        const controller = session.request = new AbortController();
        const chat = session.state.user.chat;
        const signal = controller.signal;
        let partial = '', current, problem = '', answer = '';
        if (!silent) {
            if (!spoken && box.value === raw) box.value = '';
            $('#welcome').hidden = $('#suggestions').hidden = true;
            const secret = /^\/(?:cloud|config)\s+set-key\b/i.test(text);
            A.messages.bubble(secret ? 'Изменение ключа API' : text, true);
            A.voice.mode('thinking','Думаю…');
            bottom();
        }
        A.voice.icon($('#send'), true, 'Остановить');
        $('#autoOpen').disabled = $('#unlimitedIterations').disabled = true;
        try {
            const result = await api('ask', {
                text, autoOpen:session.autoOpen.has(chat), unlimitedIterations:session.unlimitedIterations.has(chat)
            }, signal, (kind, chunk) => {
                if (kind !== 'delta' || silent || signal.aborted) return;
                if (!current) {
                    current = A.messages.bubble('',false);
                    A.voice.mode('thinking','Отвечаю…');
                }
                partial += chunk;
                current.update(partial);
            });
            answer = result.text;
            if (!silent) {
                if (current) current.finish(answer,result);
                else A.messages.bubble(answer,false,result);
                bottom();
            }
            if (/^\/commands\s/i.test(text)) A.commands.invalidate();
            try {
                const before = session.state.history;
                await refresh(silent || /^\/chat\s/i.test(text));
                if (!silent && chat === session.state.user.chat &&
                    (session.state.history.length > before.length ||
                    session.state.history.at(-1)?.question === text && !text.startsWith('/'))) offset++;
            } catch (error) { notify(error.message); }
        } catch (error) {
            problem = signal.aborted ? 'Запрос остановлен' : error.message;
            if (current) current.finish(partial + '\n\n' + problem);
            else if (!silent) A.messages.bubble(problem,false);
            bottom();
        } finally {
            session.request = null;
            $('#autoOpen').disabled = $('#unlimitedIterations').disabled = false;
            A.voice.icon($('#send'),false,'Отправить');
            if (!$('#chat').hidden) box.focus();
        }
        if (spoken && !problem && !signal.aborted && !$('#voice').hidden && !document.hidden) {
            if (answer && session.state.preferences.behavior.autoSpeak) await A.voice.readAloud(answer);
            else A.voice.readyToListen();
        } else A.voice.idle(problem);
    }

    function toggle(option, on, off) {
        if (!session.state || session.capture) return;
        const chat = session.state.user.chat;
        const enabled = !option.delete(chat);
        if (enabled) option.add(chat);
        renderOptions(chat);
        notify(enabled ? on : off);
    }
    $('#autoOpen').onclick = () => toggle(session.autoOpen,
        'Модель и сохранённые команды могут открывать приложения и сайты без подтверждения в этом чате и голосом.',
        'Подтверждение открытия включено.');
    $('#unlimitedIterations').onclick = () => toggle(session.unlimitedIterations,
        'Лимит итераций снят в этом чате и голосом. Запрос может выполняться до ручной остановки.',
        'Лимит восстановлен — 32 итерации на запрос.');
    $('#earlier').onclick = async event => {
        const button = event.currentTarget;
        button.disabled = true;
        try {
            const turns = await api('historyPage',{offset});
            A.messages.turns(turns,true);
            offset += turns.length;
            button.hidden = turns.length < 30;
        } catch (error) { notify(error.message); }
        finally { button.disabled = false; }
    };
    const send = () => ask(box.value);
    $('#compose').onsubmit = event => { event.preventDefault(); send(); };
    $('#send').onclick = event => { if (session.request) { event.preventDefault(); session.request.abort(); } };
    $('#undo').onclick = () => { navigate('chat'); ask('/undo'); };
    $('#share').onclick = () => A.copy([...document.querySelectorAll('#messages article')]
        .map(node => (node.classList.contains('mine')?'Вы: ':'Аня: ') + node.dataset.message).join('\n\n'));
    $('#attach').onclick = () => $('#file').click();
    $('#file').onchange = async event => {
        const file = event.target.files[0];
        event.target.value = '';
        if (!file) return;
        try {
            if (file.size > box.maxLength * 4) return notify('Файл слишком большой.');
            const text = await file.text();
            if (box.value.length - (box.selectionEnd-box.selectionStart) + text.length > box.maxLength || text.includes('\0'))
                return notify('Нужен текст до 4096 символов.');
            box.setRangeText(text, box.selectionStart, box.selectionEnd, 'end');
            box.focus();
        } catch { notify('Не удалось прочитать файл.'); }
    };
    A.chat = { ask, render, send };
})();
