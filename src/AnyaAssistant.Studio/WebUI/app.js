const $ = s => document.querySelector(s);
const box = $('#compose textarea'), log = $('#log'), dlg = $('dialog');
const api = async (path, data, signal) => {
    const audio = data instanceof Int16Array;
    const r = await fetch('/api/' + path, {
        headers: {'X-Anya':'studio', 'Content-Type':audio?'application/octet-stream':'application/json'},
        method:data ? 'POST' : 'GET', body:audio ? data : JSON.stringify(data), signal
    });
    if (!r.ok) throw Error('Не удалось выполнить запрос. Проверьте подключение к Ане.');
    return r;
};
let state, controller, recording;
function element(tag, text) {
    const node = document.createElement(tag);
    node.textContent = text;
    return node;
}
function show(message) { $('#notice').textContent = message; }
function bubble(text, mine, actions = []) {
    $('#welcome').hidden = true;
    const node = document.createElement('article');
    if (mine) node.className = 'mine';
    else node.append(element('strong','Аня'));
    node.append(document.createTextNode(text));
    if (actions.length) node.append(element('small', actions.join('  ·  ')));
    if (!mine && window.speechSynthesis) {
        const play = element('button','▷  Озвучить');
        play.onclick = () => {
            speechSynthesis.cancel();
            if (play.dataset.play) { reset(); return; }
            const voice = new SpeechSynthesisUtterance(text);
            voice.lang = 'ru-RU';
            const ru = speechSynthesis.getVoices().find(v => v.localService && v.lang.startsWith('ru'));
            if (!ru) { show('Выберите локальный русский голос в параметрах речи Windows.'); return; }
            voice.voice = ru;
            function reset() { play.textContent = '▷  Озвучить'; delete play.dataset.play; }
            voice.onend = voice.onerror = reset;
            play.dataset.play = '1'; play.textContent = '■  Остановить';
            speechSynthesis.speak(voice);
        };
        node.append(document.createElement('br'), play);
    }
    $('#messages').append(node);
    log.scrollTop = log.scrollHeight;
}
async function refresh(history = false) {
    state = await (await api('state')).json();
    $('#title').textContent = state.user.chat;
    $('#name').textContent = state.user.name ? ', ' + state.user.name : '';
    $('#status').textContent = state.online ? state.model : 'Ollama недоступна';
    $('.model').classList.toggle('online', state.online);
    $('#undo').disabled = !state.undoPath;
    $('#undo').title = state.undoPath || 'Нет правок в этом сеансе';
    $('#mic').disabled = !state.voice;
    if (!state.voice) $('#mic').title = 'Не найдена локальная модель Vosk';
    const chats = [...new Set([state.user.chat,...state.chats,'Основной'])];
    $('nav').replaceChildren(...chats.map(chat => {
        const b = element('button',chat);
        if (chat === state.user.chat) b.className = 'active';
        b.onclick = () => { $('aside').classList.remove('shown'); ask('/chat ' + chat, true); };
        return b;
    }));
    if (history) {
        $('#messages').replaceChildren();
        $('#welcome').hidden = false;
        for (const item of state.history) { bubble(item.question,true); bubble(item.answer,false); }
    }
}
function dialog(title, text, fields = [], submit = 'Сохранить') {
    if (dlg.open) return Promise.resolve(null);
    dlg.returnValue = '';
    $('h2').textContent = title;
    $('#body').replaceChildren(document.createTextNode(text));
    $('#accept').hidden = !submit;
    $('#accept').textContent = submit;
    const inputs = fields.map(([label, value, max]) => {
        const input = document.createElement(max > 100 ? 'textarea' : 'input');
        input.value = value; input.maxLength = max;
        if (max > 100) input.rows = 5;
        const caption = element('label', label);
        caption.append(input); $('#body').append(caption);
        return input;
    });
    dlg.showModal();
    return new Promise(resolve => dlg.onclose = () =>
        resolve(dlg.returnValue === 'yes' ? inputs.map(i => i.value.trim()) : null));
}
async function ask(text, silent = false) {
    if (controller || !text.trim() || recording || dlg.open) return;
    controller = new AbortController();
    if (!silent) { box.value = ''; bubble(text,true); }
    $('#send').textContent = '■'; $('#send').setAttribute('aria-label','Остановить');
    show('Аня отвечает…');
    try {
        const response = await api('ask',{text},controller.signal);
        let carry = '';
        const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
        while (true) {
            const {value, done} = await reader.read();
            if (done) break;
            const rows = (carry + value).split('\n'); carry = rows.pop();
            for (const row of rows) {
                const event = JSON.parse(row);
                if (event.type === 'confirm') {
                    const allow = !!(await dialog('Подтвердите действие',event.prompt,[],'Разрешить'));
                    await api('decision',{id:event.id,allow});
                } else if (event.type === 'error') throw Error(event.text);
                else if (!silent) bubble(event.text,false,event.actions);
            }
        }
        show('');
        await refresh(text.startsWith('/chat '));
    } catch(e) { show(e.name === 'AbortError' ? 'Запрос остановлен' : e.message); }
    finally { controller = null; $('#send').textContent = '↑'; $('#send').setAttribute('aria-label','Отправить'); box.focus(); }
}
$('#compose').onsubmit = e => { e.preventDefault(); ask(box.value); };
$('#send').onclick = e => { if (controller) { e.preventDefault(); controller.abort(); } };
box.onkeydown = e => { if(e.key === 'Enter' && !e.shiftKey && !e.isComposing) {e.preventDefault(); ask(box.value);} };
document.querySelectorAll('[data-q]').forEach(b => b.onclick = () => ask(b.dataset.q));
$('#undo').onclick = () => ask('/undo');
$('#menu').onclick = () => $('aside').classList.add('shown');
$('main').addEventListener('click',e => { if (!e.target.closest('#menu')) $('aside').classList.remove('shown'); });
$('#new').onclick = async () => {
    const result = await dialog('Новый чат','Можно открыть существующий чат по имени.',[['Название','',64]],'Открыть');
    if (result?.[0]) { $('aside').classList.remove('shown'); await ask('/chat ' + result[0],true); }
};
$('#prefs').onclick = async () => {
    if (!state || controller) return;
    const result = await dialog('Память и профиль','Эти данные и история чатов хранятся на вашем ПК. Очистите поля, чтобы сбросить профиль.',[
        ['Как к вам обращаться',state.user.name,60],['Что Ане стоит помнить',state.user.preferences,500]]);
    if (result) { await ask('/name ' + result[0],true); await ask('/memory ' + result[1],true); }
};
$('#tools').onclick = () => state && dialog('Инструменты','Рабочая папка\n'+state.workspace+'\n\n'+state.tools.join('\n')+'\n\nДля записи введите /write заметка.txt текст. Веб-запросы обращаются к внешним сайтам.',[],null);
$('#mic').onclick = async () => {
    if (controller) return;
    if (recording) { await recording(); return; }
    let stream, ctx;
    const close = () => { stream?.getTracks().forEach(t => t.stop()); ctx?.close(); $('#mic').classList.remove('recording'); };
    try {
        stream = await navigator.mediaDevices.getUserMedia({audio:true});
        ctx = new AudioContext({sampleRate:16000});
        await ctx.audioWorklet.addModule('/pcm.js');
        const node = new AudioWorkletNode(ctx,'pcm');
        const samples = [];
        node.port.onmessage = e => samples.push(...e.data);
        ctx.createMediaStreamSource(stream).connect(node).connect(ctx.destination);
        $('#mic').classList.add('recording');
        show('Идёт запись. Нажмите микрофон ещё раз, чтобы закончить.');
        const timer = setTimeout(() => recording?.(),30000);
        recording = async () => {
            clearTimeout(timer); recording = null; close(); show('Распознаю речь…');
            try {
                const {text} = await (await api('voice',new Int16Array(samples))).json();
                if (text) box.value = (box.value + ' ' + text).trim().slice(0,4096);
                show(text ? 'Проверьте текст перед отправкой.' : 'Речь не распознана.');
                box.focus();
            } catch(e) { show(e.message); }
        };
    } catch(e) { close(); show('Нет доступа к микрофону. Проверьте разрешения браузера.'); }
};
window.speechSynthesis?.getVoices();
refresh(true).catch(e => show(e.message));
