// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const A = window.Anya;
    const { $, api, action, dialog, element, notify, picture, session, navigate, refresh } = A;
    const results = $('#results');
    let rows = [], offset = 0, pending, revision = 0;

    function open(chat) {
        if (session.request || session.capture) return notify('Дождитесь завершения запроса.');
        navigate('chat');
        if (chat !== session.state?.user.chat) A.chat.ask('/chat ' + chat, false, true);
    }

    async function create() {
        const [name] = await dialog('Новый чат','Укажите новое имя или откройте существующий чат.',[['Название','',64]],'Открыть') || [];
        if (name) open(name);
    }

    function render(state) {
        const pins = new Set(state.pins);
        const current = state.user.chat;
        $('#pin').setAttribute('aria-pressed',String(pins.has(current)));
        $('#pin').title = pins.has(current) ? 'Открепить чат' : 'Закрепить чат';
        $('#pin').setAttribute('aria-label',$('#pin').title);
        $('#pin img').src = A.asset(pins.has(current) ? 'pin-active' : 'pin');
        const chats = new Set([...pins, current, ...state.chats, 'Основной']);
        $('#recent').replaceChildren(...[...chats].slice(0,50).map(chat => {
            const b = element('button',chat);
            b.title = chat;
            if (chat === current) b.classList.add('active');
            if (pins.has(chat)) b.classList.add('pinned');
            b.onclick = () => open(chat);
            return b;
        }));
        if (!$('#history').hidden) search();
    }

    async function pin(chat) {
        try {
            const result = await api('chatPin',{ chat, pinned:!session.state.pins.includes(chat) });
            await refresh();
            notify(result.text);
        } catch (error) { notify(error.message); }
    }

    async function remove(chat) {
        try {
            const result = chat ? await api('chatDelete', {chat}) : await api('historyClear');
            if (!result.deleted) return;
            for (const option of [session.autoOpen, session.unlimitedIterations]) {
                if (chat) option.delete(chat);
                else option.clear();
            }
            await refresh(!chat || chat === session.state.user.chat);
            notify(chat ? 'Чат удалён.' : 'История удалена.');
        } catch (error) { notify(error.message); }
    }

    function draw(query) {
        const {pins, user} = session.state;
        const map = new Map(rows.map(item => [item.chat,item]));
        for (const chat of [user.chat,...pins]) {
            if (!map.has(chat) && chat.toLowerCase().includes(query.toLowerCase())) map.set(chat, {chat});
        }
        const groups = new Map();
        for (const {chat, preview, at} of map.values()) {
            const pinned = pins.includes(chat);
            const key = pinned ? 'Закреплённые' : 'Чаты';
            if (!groups.has(key)) groups.set(key,[]);
            const row = element('button');
            row.className = 'entry' + (pinned ? ' pinned' : '');
            const badge = element('i');
            badge.className = 'badge';
            badge.append(picture(pinned ? 'pin-active' : 'chat'));
            const label = element('span', (preview || '').replace(/\s+/g,' '));
            label.prepend(element('b',chat));
            const time = at && !at.startsWith('0001') ? new Date(at).toLocaleString('ru-RU',{ dateStyle:'short',timeStyle:'short' }) : '';
            row.append(badge,label,element('time',time));
            row.onclick = () => open(chat);
            const entry = element('div');
            entry.className = 'history-entry';
            const toggle = action(pinned ? 'pin-active' : 'pin', (pinned ? 'Открепить ' : 'Закрепить ') + chat, () => pin(chat));
            toggle.setAttribute('aria-pressed', String(pinned));
            entry.append(row,toggle,action('trash','Удалить ' + chat, () => remove(chat)));
            groups.get(key).push(entry);
        }
        const fragment = document.createDocumentFragment();
        for (const key of ['Закреплённые','Чаты']) {
            if (groups.has(key)) fragment.append(element('h3',key),...groups.get(key));
        }
        if (!fragment.childElementCount) fragment.append(element('h3','Чаты не найдены'));
        results.replaceChildren(fragment);
    }

    async function search(more = false) {
        clearTimeout(pending);
        const current = ++revision;
        const query = $('#search').value.trim();
        if (!session.state) return;
        try {
            const items = await api('historySearch',{query,offset:more ? offset : 0});
            if (current !== revision) return;
            rows = more ? [...rows,...items] : items;
            offset = more ? offset + 50 : 50;
            $('#moreChats').hidden = items.filter(item => !item.at?.startsWith('0001')).length < 50;
            draw(query);
        } catch (error) {
            if (current === revision) results.replaceChildren(element('p',error.message));
        }
    }

    $('#search').oninput = () => {
        revision++;
        clearTimeout(pending);
        pending = setTimeout(search, 180);
    };
    $('#pin').onclick = () => pin(session.state.user.chat);
    $('#moreChats').onclick = () => search(true);
    $('#create').onclick = $('#new').onclick = create;
    $('#clear').onclick = () => remove(null);
    $('#export').onclick = async () => {
        try {
            const { path } = await api('historyExport');
            if (path && await dialog('История сохранена',path,[],'Копировать путь')) await A.copy(path);
        } catch (error) { notify(error.message); }
    };
    A.history = { render, search, create };
})();
