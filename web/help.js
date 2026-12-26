const HELP = `
<h2>What this does</h2>
<p>SI Signal Generator makes known pictures and sounds and sends them down a video path. Because you know exactly what went in, anything different at the far end was done by the path. Look and listen yourself, or let the Check page measure it.</p>
<h2>Test a path in five steps</h2>
<ol>
<li>On the Send page, choose SRT and fill in the address and port. If the far end is an encoder or gateway that waits for you, use Caller. If it connects to you, use Listener and give them your address.</li>
<li>Pick <b>SMPTE bars</b> and press Send. When the panel says Connected, look at the far end.</li>
<li>On the computer at the far end, open this app too. Go to Check, wait for a sender or connect to one, and press Start check. A recording of the output works as well.</li>
<li>Read the result. Lip sync, delay, lost frames, levels and sound channels each get a line, with the likely cause when something is wrong.</li>
<li>Go to Auto run for a longer session. "Quick line check" covers the usual faults in a few minutes.</li>
</ol>
<p>No second computer? Press <b>Try it here</b> next to any test. It sends the test over a real SRT connection inside this computer and measures it, so you can see what a good result looks like.</p>
<h2>Which test finds which fault</h2>
<table>
<tr><th>You suspect</th><th>Use</th></tr>
<tr><td>Wrong colours or levels</td><td>SMPTE bars and PLUGE. Check names a wrong colour matrix, a full-range mix-up or swapped colour channels.</td></tr>
<tr><td>Soft or scaled picture</td><td>The line, grid and zone plate charts. Fine lines turn grey when anything in the path scales.</td></tr>
<tr><td>Sound out of step</td><td>Sync flash and beep. Drift tests show if the offset grows over time.</td></tr>
<tr><td>Channels swapped, mixed or missing</td><td>The channel ident tests. Each channel has its own note, so Check can tell them apart.</td></tr>
<tr><td>Dropped or repeated frames</td><td>Any test with the measurement strip on. Motion tests make them easy to see.</td></tr>
<tr><td>Breaks up on busy pictures</td><td>The Load tests: noise, confetti, cuts on every frame and bitrate steps.</td></tr>
<tr><td>Poor internet link</td><td>The Network tests add loss, jitter, delay and cuts to a clean link, so you can find the SRT latency that copes.</td></tr>
<tr><td>A receiver that falls over</td><td>The Stream tests: timestamp jumps, missing tables, wrong counters, format changes and reconnects.</td></tr>
</table>
<h2>Reading the numbers</h2>
<ul>
<li><b>Lip sync.</b> Plus means the sound is late, minus means early. Viewers begin to notice at about 45 ms early or 125 ms late. ITU-R BT.1359 puts the limits of acceptability at 90 ms early and 185 ms late <sup>1</sup>. EBU R 37 asks for no more than 40 ms early or 60 ms late at the point of transmission <sup>2</sup>. This app flags anything over 25 ms.</li>
<li><b>Delay.</b> From making a frame to decoding it at the far end. It includes the encoder and the SRT latency. Between two computers it is only as good as their clocks, so set both from a time server.</li>
<li><b>SRT latency.</b> The time SRT keeps to ask for lost packets again. Start at four times the round trip, and more on a lossy link <sup>3</sup>.</li>
<li><b>Resent and reported lost.</b> Some loss is normal and SRT repairs it. If frames are lost as well, raise the latency or lower the bitrate.</li>
<li><b>Level accuracy.</b> The received chart against the original, flat area by flat area. A clean encode is under 1 %.</li>
</ul>
<h2>The measurement strip</h2>
<p>The thin row of black and white cells at the top holds the frame number, the time it was made and the test number. The checker needs it for lost frames, delay and lip sync. It survives scaling and heavy compression, but not a crop or a graphic on top. You can turn it off under Format; charts can still be judged by eye.</p>
<h2>The network simulator</h2>
<p>SRT passes through a small relay inside the app. The relay reads the link figures from the SRT packets, and the network tests make it drop, hold back or reorder packets in both directions. Random loss starts once the connection is made. Loss from the simulator comes on top of whatever your real network loses. You can also set your own conditions under Format and use them with any test.</p>
<h2>Before you use it on air</h2>
<p>Tests with a warning flash, are loud, or break the stream on purpose. Fast flashing can trigger seizures in people with photosensitive epilepsy; ITU-R BT.1702 describes the limits <sup>4</sup>. Turn monitors down before the audio level tests. Do not send the Stream fault tests to a service that viewers are watching.</p>
<h2>If nothing arrives</h2>
<ul>
<li>One end must be the caller and the other the listener. Two callers or two listeners never connect.</li>
<li>SRT uses UDP. The listener's port has to be open for UDP in its firewall and, over the internet, forwarded by its router.</li>
<li>The passphrase must match at both ends and be 10 to 79 characters long.</li>
<li>On a VPN or mobile link, try a packet size of 1128 bytes or less.</li>
<li>If the encoder speed stays below 1.00×, this computer is too slow for the format. Choose a smaller size, or your graphics card as the encoder.</li>
</ul>
<h2>Keys</h2>
<p><b>/</b> searches the tests. <b>F1</b> opens this page. Double-click a test to send it.</p>
<h2>References</h2>
<ol class="refs">
<li><a target="_blank" href="https://www.itu.int/rec/R-REC-BT.1359">ITU-R BT.1359</a>, Relative timing of sound and vision for broadcasting</li>
<li><a target="_blank" href="https://tech.ebu.ch/docs/r/r037.pdf">EBU R 37</a>, The relative timing of the sound and vision components of a television signal</li>
<li><a target="_blank" href="https://datatracker.ietf.org/doc/draft-sharabayko-srt/">The SRT Protocol</a>, IETF Internet-Draft, and Haivision's SRT Deployment Guide</li>
<li><a target="_blank" href="https://www.itu.int/rec/R-REC-BT.1702">ITU-R BT.1702</a>, Guidance for the reduction of photosensitive epileptic seizures caused by television</li>
<li>SMPTE RP 219, High-definition, standard-definition compatible color bar signal</li>
<li><a target="_blank" href="https://www.itu.int/rec/R-REC-BT.814">ITU-R BT.814</a>, PLUGE test signals, and <a target="_blank" href="https://www.itu.int/rec/R-REC-BT.2111">ITU-R BT.2111</a>, Colour bars for HDR television</li>
<li><a target="_blank" href="https://www.itu.int/rec/R-REC-BS.1770">ITU-R BS.1770</a> and <a target="_blank" href="https://tech.ebu.ch/docs/r/r128.pdf">EBU R 128</a>, Loudness</li>
<li>ETSI TR 101 290, Measurement guidelines for DVB systems</li>
<li>ANSI/SCTE 35, Digital program insertion cueing message, and ANSI/CTA-608-E, Line 21 data services</li>
</ol>`;
