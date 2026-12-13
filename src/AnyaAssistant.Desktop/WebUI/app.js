const log = document.querySelector('section');
const form = document.querySelector('form');
const input = form.querySelector('input');
const panel = document.querySelector('aside');
const send = data => window.external.sendMessage(JSON.stringify(data));
function append(text, mine = false) {
    const bubble = document.createElement('article');
    bubble.textContent = text;
    if (mine) bubble.className = 'mine';
    log.append(bubble);
    log.scrollTop = log.scrollHeight;
}
form.onsubmit = event => {
    event.preventDefault();
    if (!input.value.trim() || input.disabled) return;
    append(input.value, true);
    input.disabled = form.querySelector('button').disabled = true;
    send({ type: 'ask', text: input.value });
    input.value = '';
};
log.querySelectorAll('button').forEach(button => button.onclick = () => {
    if (input.disabled) return;
    input.value = button.textContent;
    form.requestSubmit();
});
window.external.receiveMessage(raw => {
    const message = JSON.parse(raw);
    panel.hidden = message.type !== 'confirm';
    if (!panel.hidden) {
        panel.querySelector('p').textContent = message.text;
        panel.querySelectorAll('button').forEach((button, index) => button.onclick = () => {
            panel.hidden = true;
            send({ type: 'decision', id: message.id, allow: index === 0 });
        });
    } else {
        append(message.text);
        input.disabled = form.querySelector('button').disabled = false;
        input.focus();
    }
});
