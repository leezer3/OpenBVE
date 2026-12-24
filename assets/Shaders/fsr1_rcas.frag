//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2025, The OpenBVE Project
//
//Redistribution and use in source and binary forms, with or without
//modification, are permitted provided that the following conditions are met:
//
//1. Redistributions of source code must retain the above copyright notice, this
//   list of conditions and the following disclaimer.
//2. Redistributions in binary form must reproduce the above copyright notice,
//   this list of conditions and the following disclaimer in the documentation
//   and/or other materials provided with the distribution.
//
//THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
//ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
//WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
//DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
//ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
//(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
//ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

//---------------------------------------------------------------------------------
// AMD FidelityFX SUPER RESOLUTION [FSR 1] ::: RCAS - v1.20210629
// Robust Contrast Adaptive Sharpening, second pass of the two-pass FSR 1.0
// pipeline. This pass consumes the full-resolution EASU output.
//
// Copyright (c) 2021 Advanced Micro Devices, Inc. All rights reserved.
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files(the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and / or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions :
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.IN NO EVENT SHALL THE
// COPYRIGHT OWNER(S) AND CONTRIBUTORS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.
//---------------------------------------------------------------------------------
// uSharpness is the RCAS lobe multiplier: 0 = no sharpening, 1 = maximum.
// The host maps the 0..100% UI slider directly to this range. The AMD sample
// produces the same multiplier with exp2(-stops).
//---------------------------------------------------------------------------------

#version 330 core
uniform sampler2D uSrc;
uniform float uSharpness;

out vec4 fragColor;

const float FSR_RCAS_LIMIT = (0.25 - (1.0 / 16.0));

float APrxMedRcpF1(float a)
{
	float b = uintBitsToFloat(0x7ef19fffu - floatBitsToUint(a));
	return b * (-b * a + 2.0);
}

float ARcpF1(float x)
{
	return 1.0 / x;
}

vec3 FsrRcasFetch(ivec2 p)
{
	ivec2 size = textureSize(uSrc, 0);
	return texelFetch(uSrc, clamp(p, ivec2(0), size - ivec2(1)), 0).rgb;
}

vec3 FsrRcasF(ivec2 ip)
{
	vec3 b = FsrRcasFetch(ip + ivec2(0, -1));
	vec3 d = FsrRcasFetch(ip + ivec2(-1, 0));
	vec3 e = FsrRcasFetch(ip);
	vec3 f = FsrRcasFetch(ip + ivec2(1, 0));
	vec3 h = FsrRcasFetch(ip + ivec2(0, 1));

	float mn4R = min(min(min(b.r, d.r), f.r), h.r);
	float mn4G = min(min(min(b.g, d.g), f.g), h.g);
	float mn4B = min(min(min(b.b, d.b), f.b), h.b);
	float mx4R = max(max(max(b.r, d.r), f.r), h.r);
	float mx4G = max(max(max(b.g, d.g), f.g), h.g);
	float mx4B = max(max(max(b.b, d.b), f.b), h.b);

	vec2 peakC = vec2(1.0, -4.0);
	float hitMinR = min(mn4R, e.r) * ARcpF1(4.0 * mx4R);
	float hitMinG = min(mn4G, e.g) * ARcpF1(4.0 * mx4G);
	float hitMinB = min(mn4B, e.b) * ARcpF1(4.0 * mx4B);
	float hitMaxR = (peakC.x - max(mx4R, e.r)) * ARcpF1(4.0 * mn4R + peakC.y);
	float hitMaxG = (peakC.x - max(mx4G, e.g)) * ARcpF1(4.0 * mn4G + peakC.y);
	float hitMaxB = (peakC.x - max(mx4B, e.b)) * ARcpF1(4.0 * mn4B + peakC.y);
	float lobeR = max(-hitMinR, hitMaxR);
	float lobeG = max(-hitMinG, hitMaxG);
	float lobeB = max(-hitMinB, hitMaxB);
	float lobe = max(-FSR_RCAS_LIMIT, min(max(max(lobeR, lobeG), lobeB), 0.0)) * uSharpness;

	float rcpL = APrxMedRcpF1(4.0 * lobe + 1.0);
	return vec3(
		(lobe * b.r + lobe * d.r + lobe * h.r + lobe * f.r + e.r) * rcpL,
		(lobe * b.g + lobe * d.g + lobe * h.g + lobe * f.g + e.g) * rcpL,
		(lobe * b.b + lobe * d.b + lobe * h.b + lobe * f.b + e.b) * rcpL);
}

void main()
{
	fragColor = vec4(FsrRcasF(ivec2(gl_FragCoord.xy)), 1.0);
}
