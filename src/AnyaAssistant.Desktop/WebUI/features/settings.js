// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const A = window.Anya;
    const { $, api, element, notify, refresh, session } = A;
    const tabs = $('#tabs');
    const panels = [...document.querySelectorAll('#panels .panel')];
    const modeNames = { CommandOnly:'Только команды', Local:'Локально · Ollama', Cloud:'Облако' };
    const modeName = name => modeNames[name] || name;
    const endpoints = {
        openai:'https://api.openai.com/v1/chat/completions',
        openrouter:'https://openrouter.ai/api/v1/chat/completions',
        custom:''
    };
    const dirty = new Set();
    let active = panels[0], loadedVoice = false;
    const cloud = $('#cloud').elements;

    function activate() {
        if (A.offline) return;
        if (active.id === 'commandEditor') A.commands.load();
        if (active.id === 'voicePanel' && !loadedVoice) {
            loadedVoice = true;
            A.voiceSettings.init({
                refresh,
                preview:(settings,button) => A.voice.readAloud('Привет! Я Аня.',button,settings)
            });
        }
    }

    function select(panel) {
        if (active !== panel) A.voice.leave();
        active = panel;
        panels.forEach((item,index) => {
            const selected = panel === item;
            item.hidden = !selected;
            const button = tabs.children[index];
            button.classList.toggle('active',selected);
            button.setAttribute('aria-selected',String(selected));
            button.tabIndex = selected ? 0 : -1;
        });
        $('#panels').scrollTop = 0;
        $('#'+panel.id+'Tab').scrollIntoView({block:'nearest',inline:'nearest'});
        if (!$('#settings').hidden) activate();
    }

    function open(id) {
        select($('#'+id));
        A.navigate('settings');
    }

    for (const panel of panels) {
        const button = element('button',panel.dataset.name);
        button.id = panel.id + 'Tab';
        button.setAttribute('role','tab');
        button.setAttribute('aria-controls',panel.id);
        panel.setAttribute('role','tabpanel');
        panel.setAttribute('aria-labelledby',button.id);
        button.onclick = () => select(panel);
        tabs.append(button);
    }
    tabs.onkeydown = event => {
        const i = panels.indexOf(active);
        const next = { ArrowRight:i+1, ArrowDown:i+1, ArrowLeft:i-1, ArrowUp:i-1, Home:0, End:panels.length-1 }[event.key];
        if (next === undefined) return;
        event.preventDefault();
        const button = tabs.children[(next+panels.length)%panels.length];
        button.click();
        button.focus();
    };
    select(active);
    $('#openStorage').onclick = () => open('dataPanel');

    function modeHint() {
        const mode = $('#mode').value;
        const fallback = $('#models').elements.fallback;
        fallback.disabled = mode !== 'CommandOnly';
        $('#modeHint').textContent = mode === 'Cloud' || mode === 'CommandOnly' && fallback.value === 'cloud'
            ? 'Модель и ключ API задаются во вкладке «Облако».'
            : mode === 'Local' || mode === 'CommandOnly' && fallback.value === 'local'
                ? 'Запросы и данные профиля будут переданы серверу Ollama.'
                : mode === 'CommandOnly' ? 'Команды выполняются без обращения к языковой модели.' : 'Запросы будет обрабатывать выбранный плагин.';
    }
    $('#models').onchange = modeHint;

    function updateKey() {
        const saved = session.state.cloud;
        const matches = saved && saved.endpoint === cloud.endpoint.value && saved.provider === cloud.provider.value;
        $('#clearKey').disabled = !(matches && saved?.hasKey);
        $('#keyState').textContent = (matches && saved.hasKey ? 'Ключ доступен. ' : '') +
            'Введённый ключ хранится в диспетчере учётных данных Windows для выбранного сервера.';
        cloud.endpoint.required = cloud.provider.value === 'custom';
    }

    cloud.provider.onchange = () => {
        cloud.endpoint.value = endpoints[cloud.provider.value];
        cloud.key.value = '';
        updateKey();
    };
    cloud.endpoint.oninput = () => { cloud.key.value = ''; updateKey(); };

    function populate(id, values) {
        if (dirty.has(id)) return;
        const form = $('#'+id);
        for (const input of form.elements) {
            if (!input.name || !Object.hasOwn(values,input.name)) continue;
            if (input.type === 'checkbox') input.checked = !!values[input.name];
            else input.value = values[input.name] ?? '';
        }
    }

    function render(state) {
        const { models, storage, behavior, dataDirectory, restartRequired } = state.preferences;
        const previous = $('#mode').value;
        const modes = state.modes || Object.keys(modeNames);
        $('#mode').replaceChildren(...modes.map(name => new Option(modeName(name),name)));
        if (dirty.has('models') && modes.includes(previous)) $('#mode').value = previous;
        populate('models',{ ...models, mode:state.mode });
        modeHint();
        populate('profile',state.user);
        populate('storage',storage);
        populate('cloud',state.cloud || {provider:'openai', model:'', endpoint:endpoints.openai});
        updateKey();
        populate('voiceBehavior',behavior);
        $('#saveHistory').checked = behavior.saveHistory;
        $('#workspacePath').textContent = 'Рабочая папка · ' + state.workspace;
        $('#dataPath').textContent = 'Папка данных · ' + dataDirectory;
        $('#restart').hidden = !restartRequired;
        $('#startupWarning').hidden = !state.startupWarning;
        $('#startupWarning').textContent = state.startupWarning ? 'Запущен режим команд. ' + state.startupWarning : '';
    }

    async function save(form, type, fields) {
        form.inert = true;
        try {
            const result = await api(type,fields);
            dirty.delete(form.id);
            if (form.id === 'cloud') {
                cloud.key.value = '';
                $('#cloudResult').textContent = result.text;
            }
            await refresh();
            notify(result.text);
        } catch (error) {
            notify(error.message);
            if (form.id === 'cloud') $('#cloudResult').textContent = error.message;
        } finally { form.inert = false; }
    }

    for (const [id,type] of Object.entries({models:'modelSave', profile:'profile', cloud:'cloud', storage:'storageSave'})) {
        const form = $('#'+id);
        form.oninput = () => dirty.add(id);
        form.onsubmit = event => {
            event.preventDefault();
            const fields = {};
            for (const input of form.elements) {
                if (input.name) fields[input.name] = input.type === 'checkbox' ? input.checked : input.value.trim();
            }
            save(form,type,fields);
        };
    }

    async function behavior(changes) {
        const old = session.state?.preferences.behavior;
        if (!old) return;
        $('#voiceBehavior').inert = $('#saveHistory').disabled = true;
        try {
            const reload = Object.hasOwn(changes,'saveHistory') && session.state.user.chat === 'Основной';
            await api('behavior',{ ...old,...changes });
            await refresh(reload);
            notify('Настройки сохранены.');
        } catch (error) {
            render(session.state);
            notify(error.message);
        } finally { $('#voiceBehavior').inert = $('#saveHistory').disabled = false; }
    }
    $('#voiceBehavior').onchange = event => behavior({ [event.target.name]:event.target.checked });
    $('#saveHistory').onchange = async event => {
        const saveHistory = event.target.checked;
        if (session.state.user.chat === 'Основной' && session.state.history.length &&
            !await A.dialog('Сменить режим истории?', 'Список сообщений обновится. Временная переписка не переносится.', [], 'Продолжить')) {
            event.target.checked = !saveHistory;
            return;
        }
        behavior({saveHistory});
    };
    $('#forget').onclick = async () => {
        if (await A.dialog('Очистить профиль?', 'Имя и предпочтения будут удалены для всех чатов.', [], 'Очистить'))
            save($('#profile'),'profile',{name:'',preferences:''});
    };
    $('#clearKey').onclick = () => save($('#cloud'),'cloudClear',{});
    A.settings = { activate, open, render, modeName, behavior };
})();
