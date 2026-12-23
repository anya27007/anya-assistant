// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const A = window.Anya;
    const { $, element, action, renderMarkdownInto, copy } = A;
    const log = $('#log');
    const box = $('#compose textarea');

    function transcript(text, mine) {
        const line = element('div', text);
        line.className = 'md';
        $('#lines').append(element('small', mine ? 'Вы' : 'Аня'), line);
        return line;
    }

    function bubble(text, mine, result = {}, parent = $('#messages'), lines = $('#lines')) {
        const node = element('article');
        if (mine) node.className = 'mine';
        else node.append(Object.assign(element('span'), { className:'logo' }));
        const line = element('div');
        line.className = 'md';
        lines.append(element('small', mine ? 'Вы' : 'Аня'), line);
        const content = element('div');
        content.className = 'md';
        node.append(content);
        parent.append(node);
        let frame, pending;
        function draw(value) {
            if (mine) content.textContent = value;
            else renderMarkdownInto(content, value);
            line.replaceChildren(...Array.from(content.childNodes, child => child.cloneNode(true)));
            node.dataset.message = value;
        }
        const update = value => {
            pending = value;
            frame ??= requestAnimationFrame(() => {
                frame = null;
                const follow = log.scrollHeight - log.clientHeight - log.scrollTop < 80;
                draw(pending);
                if (follow) log.scrollTop = log.scrollHeight;
                $('#transcript').scrollTop = $('#transcript').scrollHeight;
            });
        };
        function finish(value, reply = {}) {
            cancelAnimationFrame(frame);
            draw(value);
            if (reply.toolCalls?.length) {
                for (const call of reply.toolCalls) {
                    const details = element('details');
                    details.append(element('summary',call.toolName + ' · ' + call.status), element('pre',call.detail));
                    node.append(details);
                }
            } else if (reply.actions?.length) node.append(element('small', reply.actions.join(' · ')));
            if (!mine) {
                const actions = element('div');
                actions.className = 'row';
                actions.append(action('copy-muted','Копировать',() => copy(value)),
                    action('redo','Вернуть запрос в поле ввода',() => {
                        const question = node.previousElementSibling?.dataset.message;
                        if (question) { box.value = question; box.focus(); }
                    }),
                    action('speak','Озвучить',event => A.voice.readAloud(value, event.currentTarget)));
                node.append(actions);
            }
        }
        if (text) finish(text, result);
        return { update, finish };
    }

    function turns(items, prepend = false) {
        const messages = document.createDocumentFragment(), lines = document.createDocumentFragment();
        for (const item of items) {
            bubble(item.question,true,{},messages,lines);
            bubble(item.answer,false,{},messages,lines);
        }
        if (prepend) {
            const height = log.scrollHeight;
            $('#messages').prepend(messages);
            $('#lines').prepend(lines);
            log.scrollTop += log.scrollHeight - height;
        } else {
            $('#messages').replaceChildren(messages);
            $('#lines').replaceChildren(lines);
            log.scrollTop = log.scrollHeight;
        }
    }
    A.messages = { transcript, bubble, turns };
})();
